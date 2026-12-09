# CurrentMarketData

`CurrentMarketData` периодически собирает текущие рыночные данные пар: ставку финансирования, цены, объём и открытый интерес. Модуль хранит последнее состояние каждой пары в памяти, исключает устаревшие данные из выдачи и отдаёт их другим модулям через `ICurrentMarketDataModule`. Базы данных у модуля нет ([ADR 0015](../../adr/0015-current-market-data-in-memory.md)).

До 2026-12-07 модуль назывался `CurrentRates`. До 2026-12-09 он хранил котировки в schema `current_rates`; её удаляет `DatabaseMigrator`.

## Сценарии и границы

```mermaid
flowchart LR
    HTTP[GET FundingRates] --> R[GetCurrentMarketData]
    AR[Arbitrage] -->|ICurrentMarketDataModule| R
    HR[HistoricalRates] -->|ICurrentMarketDataModule| R
    C[CollectCurrentMarketData] --> EI[ExchangeIntegration.Contracts]
    R --> S[(CurrentMarketDataStore<br/>в памяти)]
    C -->|снимок биржи| S
```

| Каталог или файл | Главное содержимое |
| --- | --- |
| `GetCurrentMarketData` | Контроллер, DTO и чтение ставок через `ICurrentMarketDataModule` |
| `CollectCurrentMarketData` | Независимые циклы опроса, сборщик и настройки |
| `CurrentMarketDataStore` | Хранилище последних котировок в памяти, общее для обоих срезов |

Два среза находятся в одном проекте `FundingMonitor.CurrentMarketData`; его подключает только `ApiHost`. Отдельный `CurrentMarketData.Contracts` содержит интерфейс чтения для `Arbitrage` и `HistoricalRates`. Сборщик получает котировки через `ExchangeIntegration.Contracts`.

## Периодический сбор CollectCurrentMarketData

`CurrentCollectionBackgroundService` запускает отдельный цикл для Binance, Bybit и OKX. У каждого цикла свой таймер и DI scope на опрос. Интервал `UpdateIntervalSeconds` — 5 секунд; на нём основаны расчёт лимита запросов Binance и частота обновления фронтенда. Интервал и порог `DeactivateMissingAfterMinutes` должны быть больше 0, это проверяется при запуске. Следующий опрос биржи начинается после завершения предыдущего. Готовый снимок сохраняется сразу, пока остальные биржи могут ещё отвечать.

```mermaid
sequenceDiagram
    participant T as Цикл одной биржи
    participant C as CurrentFundingRateCollector
    participant S as CurrentMarketDataStore
    participant EI as ExchangeIntegration.Contracts
    T->>C: CollectAsync(exchange) в отдельном scope
    C->>EI: GetCurrentRatesAsync(exchange)
    alt Успешный опрос
        EI-->>C: Снимок ставок
        C->>S: Store(exchange, snapshots)
        S->>S: Свежие прежние котировки + новые → новый словарь биржи
    else Ошибка опроса
        EI-->>C: Ошибка
        C-->>T: Завершить текущую попытку
    end
```

**Хранилище.** `CurrentMarketDataStore` — singleton: для каждой биржи один неизменяемый словарь «символ → `CurrentRateSnapshot`». `Store` строит новый словарь биржи и заменяет ссылку целиком, поэтому читатель всегда видит согласованный снимок биржи без блокировок, а циклы разных бирж не мешают друг другу. После записи сборщик логирует биржу, число ставок и длительность цикла.

**Пропавшие пары.** Котировка из успешного снимка заменяет прежнюю. Пара, которой нет в успешном снимке, остаётся, пока её последняя котировка не старше `DeactivateMissingAfterMinutes`; при следующем успешном снимке устаревшие котировки удаляются. Повторное появление пары просто добавляет её снова.

**После перезапуска** котировок нет, пока биржа не ответит в первый раз (обычно несколько секунд): таблица арбитража в это время пустая, а сбор истории не находит контрактов и ждёт следующую минуту.

Модуль не сообщает об изменениях: `HistoricalRates` сам каждые 10 секунд читает активные контракты и по `NextFundingTime` и `FundingIntervalHours` определяет, какую историю пора обновить ([ADR 0014](../../adr/0014-history-collection-loop-without-broker.md)).

## Чтение текущих ставок

В срезе `GetCurrentMarketData` контроллер разбирает HTTP-параметры и формирует DTO. Контроллер, `Arbitrage` и `HistoricalRates` используют `ICurrentMarketDataModule`, который реализует `CurrentMarketDataReader`: он берёт свежие котировки из хранилища, фильтрует и сортирует их (по символу, затем по бирже) и превращает в `CurrentMarketDataView`.

```mermaid
sequenceDiagram
    participant User as HTTP client
    participant AR as Arbitrage / HistoricalRates
    participant P as FundingRatesController
    participant R as ICurrentMarketDataModule / CurrentMarketDataReader
    participant S as CurrentMarketDataStore
    alt HTTP
        User->>P: symbol?, exchanges?
        P->>R: GetCurrentMarketDataAsync(query)
    else Другой модуль
        AR->>R: GetCurrentMarketDataAsync(query)
    end
    R->>S: GetFresh(): ObservedOnUtc >= now - threshold
    S-->>R: Свежие котировки
    alt HTTP
        R-->>P: CurrentMarketDataView[] с Apr
        P-->>User: FundingRateDto[]
    else Другой модуль
        R-->>AR: CurrentMarketDataView[]
    end
```

Порог `DeactivateMissingAfterMinutes` по умолчанию равен 5 минутам. Проверка свежести выполняется **при каждом чтении**, поэтому биржа, которая давно не дала успешный набор, пропадает из выдачи и из расчёта `Arbitrage` через 5 минут, даже если её котировки ещё лежат в памяти. `IsActive` в `CurrentMarketDataView` всегда `true`: устаревшие котировки не возвращаются. `LastSeenOnUtc` — время наблюдения котировки (`ObservedOnUtc`).

`CurrentMarketDataQuery.Symbol` фильтрует по базовому активу (например, `BTC`), а не по полной паре `BTC-USDT`. `Apr` вычисляет backend при чтении по формуле `FundingApr.Calculate` из `SharedKernel` (её же использует `Arbitrage` для исторических окон); без ставки или интервала `Apr` равен 0. HTTP DTO берёт готовый `Apr`, не рассчитывая его на frontend.

## Основные файлы и проверки

- [Циклы сбора](../../../src/Modules/CurrentMarketData/CollectCurrentMarketData/CurrentCollectionBackgroundService.cs) и [сборщик](../../../src/Modules/CurrentMarketData/CollectCurrentMarketData/CurrentFundingRateCollector.cs)
- [Хранилище котировок](../../../src/Modules/CurrentMarketData/CurrentMarketDataStore.cs)
- [Формула APR](../../../src/FundingMonitor.SharedKernel/FundingApr.cs)
- [HTTP-сценарий чтения](../../../src/Modules/CurrentMarketData/GetCurrentMarketData/FundingRatesController.cs) и [реализация межмодульного контракта](../../../src/Modules/CurrentMarketData/GetCurrentMarketData/CurrentMarketDataReader.cs)
- [Проверки независимости циклов](../../../tests/FundingMonitor.CurrentMarketData.UnitTests/CurrentFundingRateCollectorTests.cs) и [чтения из хранилища](../../../tests/FundingMonitor.CurrentMarketData.UnitTests/CurrentMarketDataReaderTests.cs): сортировка, фильтры, устаревание, пропавшие пары

См. также [ADR 0015](../../adr/0015-current-market-data-in-memory.md) и [ADR 0014](../../adr/0014-history-collection-loop-without-broker.md).
