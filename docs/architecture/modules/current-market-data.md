# CurrentMarketData

`CurrentMarketData` периодически собирает текущие рыночные данные пар: ставку финансирования, цены, объём и открытый интерес. Модуль хранит последнее состояние каждой пары, исключает устаревшие данные из выдачи и публикует задания на исторический сбор. Модуль владеет schema `current_rates`, но не обращается к schema истории.

До 2026-12-07 модуль назывался `CurrentRates`. Прежнее имя сохранили schema `current_rates`, RabbitMQ exchange `current-rates.events` и имена миграций: их переименование потребовало бы переноса данных и topology без пользы для поведения.

## Сценарии и границы

```mermaid
flowchart LR
    HTTP[GET FundingRates] --> R[GetCurrentMarketData]
    AR[Arbitrage] -->|ICurrentMarketDataModule| R
    C[CollectCurrentMarketData] --> EI[ExchangeIntegration.Contracts]
    R --> DB[(current_rates)]
    C -->|ставки и Outbox в одной транзакции| DB
    P[PublishPendingEvents] -->|чтение и отметка Outbox| DB
    P --> MQ[RabbitMQ]
```

| Каталог | Главное содержимое |
| --- | --- |
| `GetCurrentMarketData` | Контроллер, DTO и чтение ставок через `ICurrentMarketDataModule` |
| `CollectCurrentMarketData` | Независимые циклы опроса, сборщик и настройки |
| `PublishPendingEvents` | Издатель Outbox, фоновый цикл, очистка опубликованных событий и настройки |
| `Persistence` | Общие DbContext, репозиторий, EF-сущности и миграции |

Три среза находятся в одном проекте `FundingMonitor.CurrentMarketData`. `ApiHost` подключает модуль целиком, а `DatabaseMigrator` регистрирует только БД. Отдельный `CurrentMarketData.Contracts` содержит интерфейс чтения для `Arbitrage` и тип события для `HistoricalRates`. Сборщик получает котировки через `ExchangeIntegration.Contracts`.

## Периодический сбор CollectCurrentMarketData

`CurrentCollectionBackgroundService` запускает отдельный цикл для Binance, Bybit и OKX. У каждого цикла свой таймер и DI scope на опрос. Интервал `UpdateIntervalSeconds` — 5 секунд; на нём основаны расчёт лимита запросов Binance и частота обновления фронтенда. Интервал и порог `DeactivateMissingAfterMinutes` должны быть больше 0, это проверяется при запуске. Следующий опрос биржи начинается после завершения предыдущего. Готовый снимок сохраняется сразу, пока остальные биржи могут ещё отвечать.

```mermaid
sequenceDiagram
    participant T as Цикл одной биржи
    participant C as CurrentFundingRateCollector
    participant DB as CurrentMarketDataRepository
    participant EI as ExchangeIntegration.Contracts
    T->>C: CollectAsync(exchange) в отдельном scope
    C->>EI: GetCurrentRatesAsync(exchange)
    alt Успешный опрос
        EI-->>C: Снимок ставок
        C->>DB: StoreSnapshotAsync(exchange, snapshots)
        DB->>DB: В транзакции прочитать строки биржи и сравнить NextFundingTime
        DB->>DB: Записать ставки и Outbox
        DB-->>C: Commit и число записанных событий
    else Ошибка опроса
        EI-->>C: Ошибка
        C-->>T: Завершить текущую попытку
    end
```

`StoreSnapshotAsync` читает предыдущий набор только для своей биржи. Те же строки используются для сравнения времени платежа, обновления и деактивации. Запрос к API биржи завершается до открытия транзакции. Циклы обновляют отдельные группы строк в общей таблице по ключу `(NormalizedSymbol, Exchange)`. После коммита сборщик логирует биржу, число ставок и событий и длительность цикла.

Новую задачу истории создаёт новая пара либо изменение `NextFundingTime` у существующей пары. Изменение только `FundingRate` или `FundingIntervalHours` событие не создаёт. Ставки и созданные events коммитятся одной PostgreSQL-транзакцией на биржу: при ошибке записи не сохраняется ни то, ни другое.

При успешном наборе отсутствующая пара деактивируется, только если её `LastSeenOnUtc` старше порога актуальности. Повторное появление пары обновляет timestamp и активирует её. Последние значения остаются в БД.

## Чтение текущих ставок

В срезе `GetCurrentMarketData` контроллер разбирает HTTP-параметры и формирует DTO. Контроллер и `Arbitrage` используют `ICurrentMarketDataModule`, который реализует `CurrentMarketDataReader`: он читает строки через `CurrentMarketDataDbContext` и сразу превращает их в `CurrentMarketDataView`. `ICurrentMarketDataRepository` отвечает только за транзакционную запись снимка: сборщик передаёт ему `CurrentRateSnapshot` биржи без промежуточной модели.

```mermaid
sequenceDiagram
    participant User as HTTP client
    participant AR as Arbitrage
    participant P as FundingRatesController
    participant S as ICurrentMarketDataModule / CurrentMarketDataReader
    participant DB as current_rates.CurrentFundingRates
    alt HTTP
        User->>P: symbol?, exchanges?
        P->>S: GetCurrentMarketDataAsync(query)
    else Arbitrage
        AR->>S: GetCurrentMarketDataAsync(query)
    end
    S->>DB: IsActive и LastSeenOnUtc >= now - threshold
    DB-->>S: Актуальные строки
    alt HTTP
        S-->>P: CurrentMarketDataView[] с Apr
        P-->>User: FundingRateDto[]
    else Arbitrage
        S-->>AR: CurrentMarketDataView[]
    end
```

Порог `DeactivateMissingAfterMinutes` по умолчанию равен 5 минутам. Проверка свежести выполняется **при каждом чтении**, даже если биржа давно не дала успешный набор и поле `IsActive` в БД ещё равно `true`. Поэтому просроченная ставка не участвует и в расчёте `Arbitrage`.

`CurrentMarketDataQuery.Symbol` фильтрует по `BaseAsset` (например, `BTC`), а не по полной паре `BTC-USDT`. `Apr` вычисляет backend при чтении по формуле `FundingApr.Calculate` из `SharedKernel` (её же использует `Arbitrage` для исторических окон); без ставки или интервала `Apr` равен 0. HTTP DTO берёт готовый `Apr`, не рассчитывая его на frontend.

## Публикация Outbox

Хранимую запись `OutboxMessage` используют сборщик при записи ставок и издатель при отправке.

```mermaid
sequenceDiagram
    participant T as OutboxPublisherBackgroundService
    participant O as OutboxPublisher
    participant DB as current_rates.OutboxMessages
    participant MQ as RabbitMQ
    T->>O: ProcessPendingAsync
    O->>DB: Читать pending по OccurredOnUtc, Id
    loop Каждое событие последовательно
        O->>O: Собрать event из Id, OccurredOnUtc, Exchange, Symbol, NextFundingTime
        O->>MQ: Publish current-rates.events / funding-rate.changed.exchange
        alt Confirmed и не returned
            MQ-->>O: Publisher confirm
            O->>DB: ProcessedOnUtc = now, Error = null
        else Ошибка публикации
            MQ-->>O: No confirm / returned / exception
            O->>DB: Attempts += 1, сохранить Error
        end
    end
```

Секция `CurrentMarketDataOutbox` задаёт опрос: по умолчанию каждые 2 секунды (`PollIntervalSeconds`) пакетами до 100 событий (`BatchSize`). Publisher confirm ожидается не дольше `RabbitMq:PublisherConfirmTimeoutSeconds` (10 секунд); без подтверждения публикация считается ошибкой. Неотправленная строка остаётся pending и будет выбрана снова. После confirm, но до отметки `ProcessedOnUtc`, возможна повторная публикация. Это `at-least-once`, не `exactly-once`. Текущий dispatcher не использует lease или распределённый захват строк и рассчитан на один экземпляр backend. Дальнейшая доставка и идемпотентное сохранение истории описаны в [сквозном сценарии](../scenarios.md).

`OutboxCleanupService` при старте и затем раз в сутки удаляет опубликованные строки (`ProcessedOnUtc` задан), которые старше `CurrentMarketDataOutbox:RetentionDays` (по умолчанию 7 дней). Неопубликованные строки не удаляются независимо от возраста.

## Данные и гарантии

`current_rates."CurrentFundingRates"` уникальна по `(NormalizedSymbol, Exchange)`. `current_rates."OutboxMessages"` содержит `Id`, `OccurredOnUtc`, снимок события в `Exchange`, `Symbol`, `NextFundingTime`, а также `ProcessedOnUtc`, `Attempts` и `Error`. JSON payload не хранится: publisher собирает `FundingRateChangedIntegrationEvent` непосредственно из типизированных колонок. Между двумя schemas нет foreign keys или EF navigation properties. Миграции применяет отдельный `DatabaseMigrator`.

## Основные файлы и проверки

- [Циклы сбора](../../../src/Modules/CurrentMarketData/CollectCurrentMarketData/CurrentCollectionBackgroundService.cs) и [сборщик](../../../src/Modules/CurrentMarketData/CollectCurrentMarketData/CurrentFundingRateCollector.cs)
- [Формула APR](../../../src/FundingMonitor.SharedKernel/FundingApr.cs)
- [Repository и транзакция](../../../src/Modules/CurrentMarketData/Persistence/CurrentMarketDataRepository.cs)
- [Цикл публикации](../../../src/Modules/CurrentMarketData/PublishPendingEvents/OutboxPublisherBackgroundService.cs) и [обработка ожидающих событий](../../../src/Modules/CurrentMarketData/PublishPendingEvents/OutboxPublisher.cs), [очистка Outbox](../../../src/Modules/CurrentMarketData/PublishPendingEvents/OutboxCleanupService.cs)
- [HTTP-сценарий чтения](../../../src/Modules/CurrentMarketData/GetCurrentMarketData/FundingRatesController.cs) и [реализация межмодульного контракта](../../../src/Modules/CurrentMarketData/GetCurrentMarketData/CurrentMarketDataReader.cs)
- [Проверки независимости циклов](../../../tests/FundingMonitor.CurrentMarketData.UnitTests/CurrentFundingRateCollectorTests.cs) и [интеграционные тесты записи](../../../tests/FundingMonitor.CurrentMarketData.IntegrationTests/Outbox/CurrentMarketDataOutboxTests.cs)

См. также [схему БД](../../database-schema.md) и [ADR 0013](../../adr/0013-simple-outbox-without-inbox.md).
