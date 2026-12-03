# HistoricalRates

`HistoricalRates` получает задания из RabbitMQ, запрашивает историю funding rates через `ExchangeIntegration`, сохраняет её идемпотентным upsert и предоставляет HTTP API истории и APR statistics. Модуль владеет schema `historical_rates` и не читает таблицы `CurrentRates`.

## Сценарии и границы

```mermaid
flowchart LR
    MQ[RabbitMQ / FundingRateChangedIntegrationEvent] --> C[CollectHistoricalRates]
    C --> EI[ExchangeIntegration.Contracts]
    C -->|upsert| DB[(historical_rates)]
    C -->|инвалидация кэша| A[GetAprStats]
    HTTP[HTTP client] --> H[GetHistory]
    HTTP --> A
    H --> DB
    A --> DB
    R[CleanupHistoricalRates] -->|удаление старых выплат| DB
```

| Каталог | Главное содержимое |
| --- | --- |
| `GetHistory` | HTTP-выдача истории с фильтрами |
| `GetAprStats` | HTTP-выдача APR, расчёт, кэш и инвалидация |
| `CollectHistoricalRates` | Воркеры RabbitMQ, топология и health check, сохранение выплат, retry и DLQ |
| `CleanupHistoricalRates` | Расписание и удаление старых выплат |
| `Persistence` | Общие DbContext, запрос чтения, миграции и `IHistoricalRatesRepository` для чтения и записи |

Четыре среза находятся в одном проекте `FundingMonitor.HistoricalRates`. `ApiHost` регистрирует модуль целиком, а `DatabaseMigrator` подключает только БД. Сбор обращается к биржам через `ExchangeIntegration.Contracts`. Воркер получает `FundingRateChangedIntegrationEvent` из `CurrentRates.Contracts`. Обработчик сообщения передаёт биржу и символ напрямую в `HistoricalRatesCollector`.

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

Сборщик и топология RabbitMQ берут список бирж из `ExchangeId.Supported`. Для каждой биржи приложение создаёт очередь сбора. Все очереди используют тип durable classic. В `appsettings.json` настройка `DefaultConcurrencyPerExchange` задаёт 10 воркеров на каждую биржу. Для отдельной биржи можно задать число воркеров через `HistoricalDataCollectionOptions:ExchangeConcurrency:<биржа>`. Каждый воркер использует собственный канал, `prefetch=1` и ручное подтверждение. Он держит не более одного сообщения без ACK, поэтому блокировка Binance не занимает воркеры Bybit и OKX.

Topology создаётся при старте до запуска consumers. `/health` пассивно проверяет exchange и четыре очереди с timeout 5 секунд; он не проверяет bindings, количество consumers или API бирж.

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
    H->>EI: История за MaxHistoryMonths
    EI-->>H: HistoricalRatePoint[]
    H->>DB: Atomic batch upsert
    DB-->>H: Commit
    H-->>P: Успех
    P-->>W: Ack
    W->>Q: BasicAck
```

`NextFundingTime` в событии служит триггером на стороне `CurrentRates`, но `HistoricalRates` не восстанавливает состояние на этот момент. Handler запрашивает актуальную историю от `now - MaxHistoryMonths` до `now`; по умолчанию это один месяц и до 1000 точек за запрос.

Inbox отсутствует. Повторная доставка того же `EventId` снова вызывает API биржи. Batch upsert по `(Exchange, NormalizedSymbol, FundingTime)` атомарно вставляет новые точки и обновляет `FundingRate`/`CollectedOnUtc` существующих. Пустой успешный ответ не выполняет SQL и также допускает ACK.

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

Worker пересоздаёт channel после shutdown и после `AsyncEventingBasicConsumer.UnregisteredAsync`. Второй сигнал важен при `basic.cancel`: удаление очереди может отменить consumer, не закрывая channel. После неожиданного disconnect worker ждёт 5 секунд перед новой попыткой.

## Чтение истории

Срез `GetHistory` объединяет HTTP-обработчик и DTO. Действие контроллера формирует `HistoricalRatesQuery`, передаёт его в `IHistoricalRatesRepository` и преобразует выплаты в ответ.

```mermaid
sequenceDiagram
    participant User as HTTP client
    participant C as HistoryController
    participant R as HistoricalRatesRepository
    participant DB as historical_rates.HistoricalFundingRates
    User->>C: GET /api/v1/History?symbol=...
    C->>R: GetHistoryAsync(query)
    R->>DB: symbol + exchanges? + from? + to?, newest first
    DB-->>R: Не более limit строк
    R-->>C: HistoricalFundingRate[]
    C-->>User: HistoricalFundingRateDto[]
```

`symbol` обязателен. `exchanges` ограничивает выборку указанными биржами. Границы `from` и `to` включительные. `limit` по умолчанию равен 1000 и ограничивается сверху тем же значением. Результат сортируется от новых выплат к старым.

## APR statistics

В срезе `GetAprStats` контроллер нормализует символ, применяет фильтр бирж и преобразует результат `AprStatsService` в HTTP-ответ. Сервис расчёта, его настройки и инвалидация кэша находятся рядом с контроллером.

```mermaid
sequenceDiagram
    participant User as HTTP client
    participant C as AprStatsController
    participant S as AprStatsService
    participant Cache as IMemoryCache
    participant DB as historical_rates
    User->>C: GET /api/v1/History/apr-stats?symbol=...
    C->>S: GetAprStatsAsync(symbol, exchanges?)
    S->>Cache: Ключ symbol + отсортированный список exchanges
    alt Cache miss
        S->>DB: История до MaxHistoryDays, limit 10000
        DB-->>S: Выплаты по биржам
        S->>S: Периоды 1,2,3,7,14,21,30 дней
        S->>Cache: Сохранить результат на 5 минут
    end
    S-->>C: AprPeriodStats[]
    C-->>User: AprPeriodStatsDto[]
```

Расчёт выполняется на backend отдельно для каждой биржи. `AprStats:Periods` задаёт полный список периодов. При отсутствии настройки используются 1, 2, 3, 7, 14, 21 и 30 дней. Для периода `days` берутся выплаты последних доступных календарных дат, после чего:

```text
TotalFundingRatePercent = Sum(FundingRate) × 100
Apr = TotalFundingRatePercent × 365 / days
AvgFundingRatePercent = TotalFundingRatePercent / PaymentsCount
```

Если доступно меньше календарных дней, знаменатель APR всё равно равен запрошенному `days`; это закреплённая legacy formula. Историческая запись не содержит funding interval, поэтому расчёт не использует `FundingIntervalHours`. Кэш живёт в памяти одного процесса и по умолчанию действует 5 минут.

После успешного сохранения непустой истории `HistoricalRatesCollector` инвалидирует APR выбранного символа для всех наборов бирж через `AprStatsCacheInvalidation`. Expiration token также защищает от повторного сохранения устаревшего результата запроса, начатого до записи. Служебные токены используют тот же ограниченный `IMemoryCache`, занимают по одной записи и истекают через 10 минут; вытеснение токена инвалидирует зависимые результаты. При ошибке записи кэш сохраняется. Инвалидация действует внутри текущего общего процесса API и сборщика; для нескольких реплик потребуется межпроцессная инвалидация.

## Очистка истории

Срез `CleanupHistoricalRates` запускает фоновую очистку ежедневно в `HistoricalRatesCleanup:RunAtMoscowTime`. В конфигурации ApiHost это 04:00 по Москве (UTC+3). Сервис удаляет одним запросом выплаты с `FundingTime` раньше текущего времени минус `RetentionDays` (90 дней). Записи ровно на границе остаются. Сервис пишет в лог число удалённых записей или ошибку очистки.

## Основные файлы и проверки

- [Воркеры RabbitMQ](../../../src/Modules/HistoricalRates/CollectHistoricalRates/HistoricalCollectionBackgroundService.cs)
- [Обработка сообщения и правила повтора](../../../src/Modules/HistoricalRates/CollectHistoricalRates/HistoricalMessageProcessor.cs)
- [Сбор истории](../../../src/Modules/HistoricalRates/CollectHistoricalRates/HistoricalRatesCollector.cs)
- [Repository и upsert](../../../src/Modules/HistoricalRates/Persistence/HistoricalRatesRepository.cs)
- [Выдача истории](../../../src/Modules/HistoricalRates/GetHistory/HistoryController.cs)
- [HTTP-обработчик APR](../../../src/Modules/HistoricalRates/GetAprStats/AprStatsController.cs) и [расчёт APR](../../../src/Modules/HistoricalRates/GetAprStats/AprStatsService.cs)
- [Очистка истории](../../../src/Modules/HistoricalRates/CleanupHistoricalRates/HistoricalRatesCleanupService.cs) и [тесты расписания](../../../tests/FundingMonitor.HistoricalRates.UnitTests/HistoricalRatesCleanupTests.cs)
- [Unit tests](../../../tests/FundingMonitor.HistoricalRates.UnitTests/HistoricalMessageProcessorTests.cs) и [integration tests](../../../tests/FundingMonitor.HistoricalRates.IntegrationTests/Persistence/HistoricalPersistenceTests.cs)

См. также [сквозные сценарии](../scenarios.md), [схему БД](../../database-schema.md), [ADR 0010](../../adr/0010-rabbitmq-for-parallel-historical-collection.md) и [ADR 0013](../../adr/0013-simple-outbox-without-inbox.md).
