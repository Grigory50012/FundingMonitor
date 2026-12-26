# Сквозные сценарии FundingMonitor

Здесь собраны только потоки, затрагивающие несколько модулей или внешних компонентов. Внутренние сценарии находятся на страницах соответствующих [модулей](modules/index.md).

## Сбор текущих ставок и истории

```mermaid
sequenceDiagram
    participant CT as Цикл CurrentMarketData (каждые 3 с)
    participant CR as CurrentMarketData
    participant EI as ExchangeIntegration.Contracts
    participant DB as Котировки в памяти
    participant HT as Цикл HistoricalRates (каждые 10 с)
    participant HDB as historical_rates
    CT->>CR: Запустить цикл сбора биржи
    CR->>EI: Получить текущие ставки биржи
    EI-->>CR: Нормализованный snapshot
    CR->>DB: Заменить снимок биржи
    HT->>CR: ICurrentMarketDataModule: активные контракты
    CR-->>HT: NextFundingTime, FundingIntervalHours
    HT->>HT: Отобрать контракты без последней выплаты
    HT->>EI: История за 31 день (до N запросов на биржу)
    EI-->>HT: Исторические выплаты
    HT->>HDB: Atomic upsert исторических точек
```

Модули не обмениваются событиями: `HistoricalRates` сам определяет по текущим данным, какой истории не хватает, и сравнивает это с последней сохранённой выплатой. Поэтому пропуск по любой причине (биржа была недоступна, приложение остановлено) закрывается следующим проходом, а повторный сбор безопасен: upsert по `(Exchange, NormalizedSymbol, FundingTime)` не создаёт дублей. Ошибка или ограничение одной биржи ставит на паузу только её проход, остальные биржи собираются дальше. Подробности — в [HistoricalRates](modules/historical-rates.md#сбор-истории) и [ADR 0014](../adr/0014-history-collection-loop-without-broker.md).

## Чтение данных пользователем

```mermaid
flowchart LR
    UI[React frontend] -->|GET OrderBook| CR[CurrentMarketData]
    UI -->|GET History| HR[HistoricalRates]
    UI -->|GET Arbitrage/funding| AR[Arbitrage / GetFundingArbitrage]
    UI -->|GET Arbitrage/futures| AF[Arbitrage / GetFuturesArbitrage]
    UI -->|Positions| PO[Positions]
    UI -->|GET Coins/…/icon| CI[CoinIcons]
    AF -->|ICurrentMarketDataModule| CR
    AR -->|ICurrentMarketDataModule| CR
    AR -->|IHistoricalRatesModule, фоновая загрузка при изменении выплат| HR
    CR --> CRM[(котировки в памяти)]
    HR --> HRDB[(historical_rates)]
    PO --> PDB[(positions)]
    CI --> CMC[CoinMarketCap]
```

Backend рассчитывает текущий APR и спред, проверяет актуальность ставок и применяет параметры запроса арбитража. В сценарии [GetFundingArbitrage](modules/arbitrage.md#getfundingarbitrage) контроллер передаёт фильтры обработчику. Пары, возможности и спред по прошлым выплатам (`spreadApr1d/3d/7d`, `positiveShare7d`, `positiveStreakDays`) заранее рассчитаны в снимке `ArbitrageSnapshotCache` без пользовательских фильтров; снимок пересчитывается, только когда изменились котировки или история ([ADR 0016](../adr/0016-arbitrage-computed-once-per-quotes.md)). Выплаты за 8 дней фоновый `FundingHistoryRefreshService` загружает в `FundingHistoryCache` при старте и затем раз в минуту, поэтому запрос не ждёт базу. Обработчик только фильтрует готовые строки и убирает пары, у которых с выплаты прошло больше минуты, а нового времени биржа не прислала. `GET History` возвращает сырые выплаты; APR истории за окна считает frontend. Frontend отображает результат и выполняет клиентскую пагинацию.

## Локальный runtime

Браузер обращается к API только через адрес фронтенда (прокси Vite), CORS выключен: у API нет входа, а в нём есть личные данные.

```mermaid
flowchart LR
    Migrator[DatabaseMigrator] --> PG[(PostgreSQL :5432)]
    Frontend[React / Vite :5173] --> API[ApiHost]
    API --> PG
    API --> EX[Binance / Bybit / OKX]
    API --> CMC[CoinMarketCap]
```

Сначала применяется `DatabaseMigrator`, затем запускается один экземпляр `ApiHost`: состояние сбора истории хранится в памяти процесса. `/health` показывает, отвечает ли база истории и есть ли свежие котировки по каждой бирже; подробности работы сборщиков — в логах.
