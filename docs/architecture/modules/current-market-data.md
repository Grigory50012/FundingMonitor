# CurrentMarketData

`CurrentMarketData` периодически собирает текущие рыночные данные пар: ставку финансирования, цены, объём и открытый интерес. Модуль хранит последнее состояние каждой пары, исключает устаревшие данные из выдачи и отдаёт их другим модулям через `ICurrentMarketDataModule`. Модуль владеет schema `current_rates`, но не обращается к schema истории.

До 2026-12-07 модуль назывался `CurrentRates`. Прежнее имя сохранили schema `current_rates` и имена миграций: их переименование потребовало бы переноса данных без пользы для поведения.

## Сценарии и границы

```mermaid
flowchart LR
    HTTP[GET FundingRates] --> R[GetCurrentMarketData]
    AR[Arbitrage] -->|ICurrentMarketDataModule| R
    HR[HistoricalRates] -->|ICurrentMarketDataModule| R
    C[CollectCurrentMarketData] --> EI[ExchangeIntegration.Contracts]
    R --> DB[(current_rates)]
    C -->|ставки| DB
```

| Каталог | Главное содержимое |
| --- | --- |
| `GetCurrentMarketData` | Контроллер, DTO и чтение ставок через `ICurrentMarketDataModule` |
| `CollectCurrentMarketData` | Независимые циклы опроса, сборщик и настройки |
| `Persistence` | Общие DbContext, репозиторий, EF-сущности и миграции |

Два среза находятся в одном проекте `FundingMonitor.CurrentMarketData`. `ApiHost` подключает модуль целиком, а `DatabaseMigrator` регистрирует только БД. Отдельный `CurrentMarketData.Contracts` содержит интерфейс чтения для `Arbitrage` и `HistoricalRates`. Сборщик получает котировки через `ExchangeIntegration.Contracts`.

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
        DB->>DB: Прочитать строки биржи
        DB->>DB: Обновить ставки, деактивировать пропавшие
        DB-->>C: SaveChanges
    else Ошибка опроса
        EI-->>C: Ошибка
        C-->>T: Завершить текущую попытку
    end
```

`StoreSnapshotAsync` читает предыдущий набор только для своей биржи. Те же строки используются для обновления и деактивации, всё записывается одним `SaveChanges`. Запрос к API биржи завершается до записи. Циклы обновляют отдельные группы строк в общей таблице по ключу `(NormalizedSymbol, Exchange)`. После записи сборщик логирует биржу, число ставок и длительность цикла.

Модуль не сообщает об изменениях: `HistoricalRates` сам раз в минуту читает активные контракты и по `NextFundingTime` и `FundingIntervalHours` определяет, какую историю пора обновить ([ADR 0014](../../adr/0014-history-collection-loop-without-broker.md)).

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

## Данные и гарантии

`current_rates."CurrentFundingRates"` уникальна по `(NormalizedSymbol, Exchange)`. Таблица Outbox удалена миграцией `RemoveOutbox` (2026-12-08). Между двумя schemas нет foreign keys или EF navigation properties. Миграции применяет отдельный `DatabaseMigrator`.

## Основные файлы и проверки

- [Циклы сбора](../../../src/Modules/CurrentMarketData/CollectCurrentMarketData/CurrentCollectionBackgroundService.cs) и [сборщик](../../../src/Modules/CurrentMarketData/CollectCurrentMarketData/CurrentFundingRateCollector.cs)
- [Формула APR](../../../src/FundingMonitor.SharedKernel/FundingApr.cs)
- [Repository](../../../src/Modules/CurrentMarketData/Persistence/CurrentMarketDataRepository.cs)
- [HTTP-сценарий чтения](../../../src/Modules/CurrentMarketData/GetCurrentMarketData/FundingRatesController.cs) и [реализация межмодульного контракта](../../../src/Modules/CurrentMarketData/GetCurrentMarketData/CurrentMarketDataReader.cs)
- [Проверки независимости циклов](../../../tests/FundingMonitor.CurrentMarketData.UnitTests/CurrentFundingRateCollectorTests.cs) и [интеграционные тесты записи](../../../tests/FundingMonitor.CurrentMarketData.IntegrationTests/Persistence/CurrentMarketDataRepositoryTests.cs)

См. также [схему БД](../../database-schema.md) и [ADR 0014](../../adr/0014-history-collection-loop-without-broker.md).
