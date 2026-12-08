# HistoricalRates

`HistoricalRates` получает задания из RabbitMQ, запрашивает историю funding rates через `ExchangeIntegration`, сохраняет её идемпотентным upsert и предоставляет HTTP API истории. Модуль владеет schema `historical_rates` и не читает таблицы `CurrentMarketData`.

## Сценарии и границы

```mermaid
flowchart LR
    MQ[RabbitMQ / FundingRateChangedIntegrationEvent] --> C[CollectHistoricalRates]
    C --> EI[ExchangeIntegration.Contracts]
    C -->|upsert| DB[(historical_rates)]
    HTTP[HTTP client] --> H[GetHistory]
    H --> DB
    R[CleanupHistoricalRates] -->|удаление старых выплат| DB
    A[Arbitrage] --> P[GetFundingPayments / HistoricalRates.Contracts]
    P --> DB
```

| Каталог | Главное содержимое |
| --- | --- |
| `GetHistory` | HTTP-выдача истории с фильтрами |
| `CollectHistoricalRates` | Воркеры RabbitMQ, топология и health check, сохранение выплат, retry и DLQ |
| `CleanupHistoricalRates` | Расписание и удаление старых выплат |
| `GetFundingPayments` | `IHistoricalRatesModule` для других модулей: выплаты всех контрактов за период `[since, until]` |
| `Persistence` | Общие DbContext, миграции и `IHistoricalRatesRepository`: запись выплат и один метод чтения `GetPaymentsAsync(PaymentsQuery)` для обоих срезов |

Срезы находятся в одном проекте `FundingMonitor.HistoricalRates`. Другим модулям история доступна только через `FundingMonitor.HistoricalRates.Contracts` (`IHistoricalRatesModule`, `FundingPaymentView`); сейчас его читает `Arbitrage`. `ApiHost` регистрирует модуль целиком, а `DatabaseMigrator` подключает только БД. Сбор обращается к биржам через `ExchangeIntegration.Contracts`. Воркер получает `FundingRateChangedIntegrationEvent` из `CurrentMarketData.Contracts`. Обработчик сообщения передаёт биржу и символ напрямую в `HistoricalRatesCollector`.

## Topology и workers

В `CollectHistoricalRates/` находятся обработчик, параметры сбора, классификация ошибок, воркеры и настройка RabbitMQ.

```mermaid
flowchart LR
    X[current-rates.events<br/>durable direct exchange]
    X -->|funding-rate.changed.binance| B[historical-rates.collect.binance]
    X -->|funding-rate.changed.bybit| Y[historical-rates.collect.bybit]
    X -->|funding-rate.changed.okx| O[historical-rates.collect.okx]
    X -->|historical-rates.dead| D[historical-rates.dead]
    B --> BW[Binance worker pool]
    Y --> YW[Bybit worker pool]
    O --> OW[OKX worker pool]
```

Сборщик и топология RabbitMQ берут список бирж из `ExchangeId.Supported`. Для каждой биржи приложение создаёт очередь сбора. Все очереди используют тип durable classic. В `appsettings.json` настройка `DefaultConcurrencyPerExchange` задаёт 10 воркеров на каждую биржу; значение должно быть больше 0, иначе очередь биржи росла бы без обработчика. Каждый воркер использует собственный канал, `prefetch=1` и ручное подтверждение. Он держит не более одного сообщения без ACK, поэтому блокировка Binance не занимает воркеры Bybit и OKX.

Имя exchange, тип и версия сообщения и формат routing key объявлены один раз в `FundingRateChangedIntegrationEvent` (`CurrentMarketData.Contracts`); их используют и Outbox-издатель, и `RabbitMqTopology`. Модуль сам подключает транспорт `AddFundingMonitorMessaging`; повторный вызов из другого модуля ничего не регистрирует. Topology создаётся при старте до запуска consumers. `/health` пассивно проверяет exchange и четыре очереди с timeout 5 секунд; он не проверяет bindings, количество consumers или API бирж.

## Успешная обработка

`RunChannelAsync` открывает канал и поддерживает подписку. `HandleDeliveryAsync` обрабатывает одну доставку в отдельном DI scope и отправляет ACK, если процессор подтвердил результат. `ReadMessage` проверяет данные сообщения и читает число попыток из заголовка.

```mermaid
sequenceDiagram
    participant Q as Очередь биржи
    participant W as HistoricalCollectionBackgroundService
    participant P as HistoricalMessageProcessor
    participant H as HistoricalRatesCollector
    participant EI as ExchangeIntegration.Contracts
    participant DB as historical_rates
    Q->>W: FundingRateChangedIntegrationEvent
    W->>W: Проверить envelope, version, type, EventId и exchange
    W->>P: ProcessAsync(event, retryCount)
    P->>H: CollectAsync(exchange, symbol)
    H->>EI: История за 31 день
    EI-->>H: HistoricalRatePoint[]
    H->>DB: Atomic batch upsert
    DB-->>H: Commit
    H-->>P: Успех
    P-->>W: Ack
    W->>Q: BasicAck
```

`NextFundingTime` в событии служит триггером на стороне `CurrentMarketData`, но `HistoricalRates` не восстанавливает состояние на этот момент. Handler при каждом событии запрашивает всю историю за последний 31 день (`HistoricalRatesCollector.HistoryDays`): 30 дней, которые показывает фронтенд, и выплата перед ними. Глубина задана в коде, а не в настройках: окно должно помещаться в одну страницу Binance. Поэтому пропуск в любом месте окна, например после недоступности биржи, закрывается следующим событием этой пары. Как шлюзы читают окно постранично, описано в [ExchangeIntegration](exchange-integration.md).

Inbox отсутствует. Повторная доставка того же `EventId` снова вызывает API биржи. Batch upsert по `(Exchange, NormalizedSymbol, FundingTime)` атомарно вставляет новые точки, а существующую строку обновляет (`FundingRate` и `CollectedOnUtc`), только если биржа изменила ставку. Поэтому повторное чтение всего окна не перезаписывает неизменённые строки и не нагружает VACUUM. Пустой успешный ответ не выполняет SQL и также допускает ACK.

## Retry, DLQ и malformed messages

```mermaid
sequenceDiagram
    participant Q as Исходная очередь
    participant P as HistoricalMessageProcessor
    participant X as current-rates.events
    participant D as historical-rates.dead
    Q->>P: Сообщение с x-retry-count
    alt Transient error и retryCount < MaxRetries
        P->>P: Wait RetryDelaySeconds
        P->>X: Publish копию в routing key биржи
        X-->>P: Confirmed и не returned
        P->>Q: ACK original
    else Permanent error или retries исчерпаны
        P->>X: Publish копию в historical-rates.dead
        X-->>P: Confirmed и не returned
        P->>Q: ACK original
    else Replacement не подтверждён или shutdown
        P-->>Q: Оставить original unacked
    end
```

По умолчанию разрешено 3 retries с задержкой 30 секунд. Timeout, HTTP 408/429/5xx, rate limit и прочие availability failures повторяются. Ошибки validation/not found/conflict, authentication и geographic restriction сразу направляются в DLQ. Некорректный JSON или envelope публикуется в DLQ как `MalformedHistoricalMessage` с исходным body в Base64. Исходное сообщение получает ACK только после confirmed-публикации replacement; иначе channel закрывается, и broker возвращает unacked delivery.

Время создания envelope для `MalformedHistoricalMessage` берётся из внедрённого `TimeProvider`. Unit-тест проверяет timestamp с помощью `FakeTimeProvider`.

Когда биржа возвращает ошибку, сборщик сохраняет её код и тип во вложенном исключении `HistoricalRatesCollector.ExchangeRequestException`. По этим полям обработчик выбирает повтор или DLQ.

При остановке приложения ожидание перед повтором прерывается, и исходное сообщение остаётся без ACK. В логах запланированный повтор отмечается как `Warning`, а подтверждённая отправка в DLQ как `Error`.

Восстановление после обрыва связи с RabbitMQ выполняет приложение, встроенное восстановление клиента выключено: `RabbitMqConnection` заменяет закрытое соединение, издатель пересоздаёт свой channel, а worker пересоздаёт channel и consumer после shutdown и после `AsyncEventingBasicConsumer.UnregisteredAsync`. Проверено перезапуском брокера: все 30 consumers и публикация восстанавливаются за несколько секунд. Второй сигнал важен при `basic.cancel`: удаление очереди может отменить consumer, не закрывая channel. После неожиданного disconnect worker ждёт 5 секунд перед новой попыткой, после остальных перезапусков — 1 секунду. Пауза нужна, когда сообщение остаётся без ACK: broker сразу доставляет его снова, и без паузы постоянная ошибка, например неподтверждённая публикация в DLQ, превратилась бы в непрерывный цикл.

## Чтение истории

Срез `GetHistory` объединяет HTTP-обработчик и DTO. Действие контроллера формирует `PaymentsQuery` (символ, биржи, `from`), читает выплаты тем же методом репозитория, что и `GetFundingPayments`, сортирует их от новых к старым и преобразует в ответ. `PaymentsQuery` включает обе границы периода; не заданная граница оставляет период открытым с этой стороны, а без символа и бирж читаются все контракты.

```mermaid
sequenceDiagram
    participant User as HTTP client
    participant C as HistoryController
    participant R as HistoricalRatesRepository
    participant DB as historical_rates.HistoricalFundingRates
    User->>C: GET /api/v1/History?symbol=...
    C->>R: GetPaymentsAsync(query)
    R->>DB: symbol + exchanges? + from?
    DB-->>R: Выплаты в диапазоне
    R-->>C: HistoricalFundingRate[]
    C-->>User: HistoricalFundingRateDto[], newest first
```

`symbol` обязателен. `exchanges` ограничивает выборку указанными биржами. Символ без дефиса (`BTC`) или неизвестная биржа возвращают `400 Bad Request` с ошибкой под именем параметра. `from` — начало периода включительно; без него отдаётся вся хранимая история. Конец периода — текущий момент. Ограничения по числу строк нет: объём истории символа ограничен сроком хранения (90 дней почасовых выплат — 2160 строк на биржу). Результат сортируется от новых выплат к старым.

Frontend запрашивает 31 день (`from` = сейчас − 31 день): самый длинный период графика и окно APR — 30 дней, плюс день, чтобы была известна выплата перед окном. История каждой биржи запрашивается отдельно, под символом этой биржи.

## APR по периодам

Backend не рассчитывает исторический APR. Frontend получает выплаты через `GET /api/v1/History` (отдельный запрос на каждую биржу) и считает APR за скользящие окна 1, 2, 3, 7, 14, 21 и 30 дней: `Sum(FundingRate) × 100 × 365 / days` по выплатам в интервале `(now − days, now]`. Подробности — в [ADR 0007](../../adr/0007-apr-calculation-methodology.md).

## Очистка истории

Срез `CleanupHistoricalRates` запускает фоновую очистку ежедневно в `HistoricalRatesCleanup:RunAtMoscowTime`. В конфигурации ApiHost это 04:00 по Москве (UTC+3). Сервис удаляет одним запросом выплаты с `FundingTime` раньше текущего времени минус `RetentionDays` (90 дней). Записи ровно на границе остаются. Сервис пишет в лог число удалённых записей или ошибку очистки.

## Основные файлы и проверки

- [Воркеры RabbitMQ](../../../src/Modules/HistoricalRates/CollectHistoricalRates/HistoricalCollectionBackgroundService.cs)
- [Обработка сообщения и правила повтора](../../../src/Modules/HistoricalRates/CollectHistoricalRates/HistoricalMessageProcessor.cs)
- [Сбор истории](../../../src/Modules/HistoricalRates/CollectHistoricalRates/HistoricalRatesCollector.cs)
- [Repository и upsert](../../../src/Modules/HistoricalRates/Persistence/HistoricalRatesRepository.cs)
- [Выдача истории](../../../src/Modules/HistoricalRates/GetHistory/HistoryController.cs)
- [Очистка истории](../../../src/Modules/HistoricalRates/CleanupHistoricalRates/HistoricalRatesCleanupService.cs) и [тесты расписания](../../../tests/FundingMonitor.HistoricalRates.UnitTests/HistoricalRatesCleanupTests.cs)
- [Unit tests](../../../tests/FundingMonitor.HistoricalRates.UnitTests/HistoricalMessageProcessorTests.cs) и [integration tests](../../../tests/FundingMonitor.HistoricalRates.IntegrationTests/Persistence/HistoricalPersistenceTests.cs)

См. также [сквозные сценарии](../scenarios.md), [схему БД](../../database-schema.md), [ADR 0010](../../adr/0010-rabbitmq-for-parallel-historical-collection.md) и [ADR 0013](../../adr/0013-simple-outbox-without-inbox.md).
