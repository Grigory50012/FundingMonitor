# CurrentMarketData

`CurrentMarketData` периодически собирает текущие рыночные данные пар: ставку финансирования, цены, объём и открытый интерес. Модуль хранит последнее состояние каждой пары в памяти, исключает устаревшие данные из выдачи и отдаёт их другим модулям через `ICurrentMarketDataModule`. Кроме того, по запросу терминала читает с биржи стакан заявок пары. Базы данных у модуля нет ([ADR 0015](../../adr/0015-current-market-data-in-memory.md)).

До 2026-12-07 модуль назывался `CurrentRates`. До 2026-12-09 он хранил котировки в schema `current_rates`; её удаляет `DatabaseMigrator`.

## Сценарии и границы

```mermaid
flowchart LR
    AR[Arbitrage] -->|ICurrentMarketDataModule| R
    HR[HistoricalRates] -->|ICurrentMarketDataModule| R
    C[CollectCurrentMarketData] --> EI[ExchangeIntegration.Contracts]
    R --> S[(CurrentMarketDataStore<br/>в памяти)]
    C -->|снимок биржи| S
    UI[Терминалы на страницах пары и позиции] -->|GET /api/v1/OrderBook| OB[GetOrderBook]
    OB -->|IExchangeOrderBookModule| EI
```

| Каталог или файл | Главное содержимое |
| --- | --- |
| `GetCurrentMarketData` | Чтение ставок через `ICurrentMarketDataModule` |
| `CollectCurrentMarketData` | Независимые циклы опроса, сборщик и настройки |
| `GetOrderBook` | `GET /api/v1/OrderBook`, кэш стакана на секунду |
| `CheckHealth` | Проверка `current-quotes` для `/health` |
| `CurrentMarketDataStore` | Хранилище последних котировок в памяти, общее для обоих срезов |

Три среза находятся в одном проекте `FundingMonitor.CurrentMarketData`; его подключает только `ApiHost`. Отдельный `CurrentMarketData.Contracts` содержит интерфейс чтения для `Arbitrage` и `HistoricalRates`. Сборщик получает котировки, а `GetOrderBook` — стакан через `ExchangeIntegration.Contracts`.

## Периодический сбор CollectCurrentMarketData

`CurrentCollectionBackgroundService` опрашивает Binance, Bybit и OKX по одному общему таймеру: первый такт — сразу при запуске; на каждом такте опросы бирж стартуют одновременно, каждый в своём DI scope, поэтому ноги пары берутся из одного момента (ответы приходят с разницей в доли секунды). Интервал `UpdateIntervalSeconds` — 3 секунды; на нём основан расчёт лимита запросов Binance. Интервал и порог `DeactivateMissingAfterMinutes` должны быть больше 0, это проверяется при запуске. Если прошлый опрос биржи ещё идёт, она пропускает такт и ждёт следующего общего — медленная биржа не задерживает остальные и не сбивается с общего ритма. Готовый снимок сохраняется сразу, пока остальные биржи могут ещё отвечать.

```mermaid
sequenceDiagram
    participant T as Такт общего таймера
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

**Хранилище.** `CurrentMarketDataStore` — singleton: для каждой биржи один неизменяемый словарь «символ → `CurrentRateSnapshot`». `Store` строит новый словарь биржи и заменяет ссылку целиком, поэтому читатель всегда видит согласованный снимок биржи без блокировок, а циклы разных бирж не мешают друг другу. Успешный ответ без единой ставки считается сбоем и не сохраняется, иначе `/health` принял бы биржу за уже работавшую.

**Журнал.** Обычный опрос пишется на Debug: таких строк 86 тысяч в сутки, до 2026-12-26 они занимали 84% журнала. В Information попадают только события: первые котировки биржи, восстановление после сбоя (число неудачных опросов и длительность) и опрос дольше интервала, из-за которого биржа пропускает такты. Причину сбоя пишет шлюз биржи.

**Пропавшие пары.** Котировка из успешного снимка заменяет прежнюю. Пара, которой нет в успешном снимке, остаётся, пока её последняя котировка не старше `DeactivateMissingAfterMinutes`; при следующем успешном снимке устаревшие котировки удаляются. Исключение — контракт, которого нет среди торгуемых (`CurrentRates.TradingSymbols`): его котировка удаляется сразу, потому что цена заморожена и даёт ложный спред ([состояние инструментов](exchange-integration.md#состояние-инструментов-и-делистинг)). Повторное появление пары просто добавляет её снова.

**После перезапуска** котировок нет, пока биржа не ответит в первый раз (обычно несколько секунд): таблица арбитража в это время пустая, а сбор истории не находит контрактов и ждёт следующую проверку (через 10 секунд).

Модуль не сообщает об изменениях: `HistoricalRates` сам каждые 10 секунд читает активные контракты и по `NextFundingTime` и `FundingIntervalHours` определяет, какую историю пора обновить ([ADR 0014](../../adr/0014-history-collection-loop-without-broker.md)).

## Чтение текущих ставок

В срезе `GetCurrentMarketData` `CurrentMarketDataReader` реализует `ICurrentMarketDataModule`: берёт свежие котировки из хранилища, сортирует их (по символу, затем по бирже) и превращает в `CurrentMarketDataView`. Им пользуются `Arbitrage` и `HistoricalRates`. HTTP-эндпоинта текущих ставок нет: `GET /api/v1/FundingRates` удалён 2026-12-09, потому что интерфейс его не вызывал; текущие данные пар видны в ответах `Arbitrage`.

```mermaid
sequenceDiagram
    participant AR as Arbitrage / HistoricalRates
    participant R as ICurrentMarketDataModule / CurrentMarketDataReader
    participant S as CurrentMarketDataStore
    AR->>R: GetCurrentMarketDataAsync()
    R->>S: GetFresh(): ObservedOnUtc >= now - threshold
    S-->>R: Свежие котировки
    R-->>AR: CurrentMarketDataView[] с Apr
```

Порог `DeactivateMissingAfterMinutes` по умолчанию равен 5 минутам. Проверка свежести выполняется **при каждом чтении**, поэтому биржа, которая давно не дала успешный набор, пропадает из расчёта `Arbitrage` и из цикла истории через 5 минут, даже если её котировки ещё лежат в памяти. `LastSeenOnUtc` — время наблюдения котировки (`ObservedOnUtc`).

`Apr` вычисляет backend при чтении по формуле `FundingApr.Calculate` из `SharedKernel` (её же использует `Arbitrage` для исторических окон); без ставки или интервала `Apr` равен 0.

## Стакан заявок

`GET /api/v1/OrderBook?exchange=Bybit&symbol=FIGHT-USDT` отдаёт `OrderBookDto`: уровни bids (от лучшей цены вниз) и asks (от лучшей вверх) — у Binance 500 на сторону, у Bybit 1000, у OKX 400, количество в единицах символа биржи (у OKX уже переведено из контрактов в монеты), время чтения. Символ — биржевой в нормализованном виде (`1000PEPE-USDT` у Binance), как в строке арбитража. Неизвестная биржа или неверный символ — `400`, сбой биржи — `502` с кодом ошибки в `title`.

Стакан не собирается в фоне и не хранится: его читают с биржи, только когда запрашивает страница пары или позиции (терминал развёрнут, вкладка видна, раз в 2 секунды). `OrderBookCache` держит ответ 1 секунду по паре (биржа, символ), и одновременные запросы ждут один запрос к бирже, поэтому несколько открытых вкладок не умножают нагрузку. Запрос к бирже не зависит от отмены одного клиента и ограничен 10 секундами; по их истечении ответ — `502` с кодом `Exchange.Timeout`.

## Основные файлы и проверки

- [Циклы сбора](../../../src/Modules/CurrentMarketData/CollectCurrentMarketData/CurrentCollectionBackgroundService.cs) и [сборщик](../../../src/Modules/CurrentMarketData/CollectCurrentMarketData/CurrentFundingRateCollector.cs)
- [Хранилище котировок](../../../src/Modules/CurrentMarketData/CurrentMarketDataStore.cs)
- [Проверка `/health` по котировкам](../../../src/Modules/CurrentMarketData/CheckHealth/CurrentQuotesHealthCheck.cs) (`current-quotes`): `Degraded`, пока нет первых котировок или у одной из бирж нет свежих; `Unhealthy`, когда свежих нет ни у одной
- [Формула APR](../../../src/FundingMonitor.SharedKernel/FundingApr.cs)
- [Реализация межмодульного контракта](../../../src/Modules/CurrentMarketData/GetCurrentMarketData/CurrentMarketDataReader.cs)
- [Эндпоинт стакана](../../../src/Modules/CurrentMarketData/GetOrderBook/OrderBookController.cs) и [кэш на секунду](../../../src/Modules/CurrentMarketData/GetOrderBook/OrderBookCache.cs), [проверки кэша](../../../tests/FundingMonitor.CurrentMarketData.UnitTests/GetOrderBook/OrderBookCacheTests.cs)
- [Проверки независимости циклов](../../../tests/FundingMonitor.CurrentMarketData.UnitTests/CollectCurrentMarketData/CurrentFundingRateCollectorTests.cs) и [чтения из хранилища](../../../tests/FundingMonitor.CurrentMarketData.UnitTests/GetCurrentMarketData/CurrentMarketDataReaderTests.cs): сортировка, устаревание, пропавшие пары

См. также [ADR 0015](../../adr/0015-current-market-data-in-memory.md) и [ADR 0014](../../adr/0014-history-collection-loop-without-broker.md).
