# Архитектура FundingMonitor

FundingMonitor — модульный монолит. Один `FundingMonitor.ApiHost` собирает шесть изолированных модулей. Межмодульные зависимости проходят через `Contracts`. Каждый модуль группирует реализацию по сценариям внутри своего проекта.

## Общая карта

```mermaid
flowchart LR
    UI[React frontend] --> Host[ApiHost]
    Host --> EI[ExchangeIntegration]
    Host --> CR[CurrentMarketData]
    Host --> HR[HistoricalRates]
    Host --> AR[Arbitrage]
    Host --> PO[Positions]
    Host --> CI[CoinIcons]
    CR[CurrentMarketData] -->|sync via Contracts| EI[ExchangeIntegration]
    HR[HistoricalRates] -->|sync via Contracts| EI
    AR[Arbitrage] -->|sync via Contracts| CR
    AR -->|sync via Contracts| HR
    HR -->|sync via Contracts| CR
    CR --> CRM[(котировки в памяти)]
    HR --> HRS[(historical_rates schema)]
    EI --> EX[Binance / Bybit / OKX]
    PO --> POS[(positions schema)]
    CI --> CMC[CoinMarketCap]
    Migrator[DatabaseMigrator] --> HRS
    Migrator --> POS
```

| Модуль | Ответственность | Состояние |
| --- | --- | --- |
| `ExchangeIntegration` | SDK бирж, нормализация, rate limits | Без persistence |
| `CurrentMarketData` | Сбор, актуальность и выдача текущих ставок | В памяти ([ADR 0015](../adr/0015-current-market-data-in-memory.md)) |
| `HistoricalRates` | Исторический сбор с повторами, выдача выплат | schema `historical_rates`, расписание сбора в памяти |
| `Arbitrage` | Расчёт арбитражных возможностей | Без persistence, снимок пар и кэш истории выплат в памяти |
| `Positions` | Позиции, внесённые пользователем ([ADR 0018](../adr/0018-manual-positions-module.md)) | schema `positions` |
| `CoinIcons` | Иконки монет для таблиц с CoinMarketCap | Файлы на диске |

Подробная карта и статус проверки: [модули](modules/index.md). Межмодульные потоки: [сквозные сценарии](scenarios.md).

## Проекты реализации и контракты

`ExchangeIntegration`, `CurrentMarketData` и `HistoricalRates` содержат один проект реализации и отдельный проект `Contracts` с C#-интерфейсами и DTO для других модулей. `Arbitrage` содержит один проект реализации и читает `CurrentMarketData.Contracts` и `HistoricalRates.Contracts`; `HistoricalRates` читает `CurrentMarketData.Contracts`. `Positions` и `CoinIcons` не ссылаются на другие модули: их данные с рыночными соединяет фронтенд.

`FundingMonitor.SharedKernel` содержит общие примитивы и каталог бирж. Каталог задаёт поддерживаемые биржи, форматы символов и торговые ссылки. Архитектурные тесты проверяют ссылки между проектами, зависимости сборок, публичные контракты и изоляцию схем базы данных.

## Данные и сбор истории

В PostgreSQL хранятся история выплат и позиции: schema `historical_rates` принадлежит `HistoricalRates`, `positions` — `Positions`. Текущие котировки `CurrentMarketData` держит в памяти процесса и восстанавливает за секунды после перезапуска ([ADR 0015](../adr/0015-current-market-data-in-memory.md)). Cross-schema queries, foreign keys и EF navigation properties между модулями запрещены. Миграции применяет отдельный `FundingMonitor.DatabaseMigrator`; он же удаляет schema удалённых модулей. `ApiHost` не изменяет schema при запуске.

Модули не обмениваются событиями и брокер не используется. `HistoricalRates` каждые 10 секунд читает активные контракты через `ICurrentMarketDataModule`, сравнивает последнюю наступившую выплату с последней сохранённой и собирает историю отставших контрактов; upsert по `(Exchange, NormalizedSymbol, FundingTime)` делает повторный сбор безопасным. Состояние сбора хранится в памяти и восстанавливается из истории при старте, поэтому запускается один экземпляр backend ([ADR 0014](../adr/0014-history-collection-loop-without-broker.md)).

## HTTP

| Метод | Маршрут | Модуль |
| --- | --- | --- |
| GET | `/api/v1/History` | HistoricalRates |
| GET | `/api/v1/OrderBook` | CurrentMarketData |
| GET | `/api/v1/Arbitrage/funding` | Arbitrage |
| GET | `/api/v1/Arbitrage/futures` | Arbitrage |
| GET | `/api/v1/Arbitrage/coins` | Arbitrage |
| GET | `/api/v1/Arbitrage/funding/pair` | Arbitrage |
| GET, POST | `/api/v1/Positions` | Positions |
| GET, PUT, DELETE | `/api/v1/Positions/{id}` | Positions |
| POST | `/api/v1/Positions/{id}/close` | Positions |
| GET | `/api/v1/Coins/{coin}/icon` | CoinIcons |
| GET | `/health` | ApiHost; проверки HistoricalRates (база) и CurrentMarketData (котировки) |

В Development доступны `/openapi/v1.json` и `/scalar`. Frontend отображает рассчитанные backend значения текущего APR, spread и freshness, а также выполняет клиентские фильтрацию и сортировку. `/api/v1/History` отдаёт сырые выплаты; APR истории за окна считает frontend.

## Связанные документы

- [Принципы разработки backend](backend-principles.md)
- [Модули](modules/index.md)
- [Сквозные сценарии](scenarios.md)
- [ADR 0012: строгий модульный монолит](../adr/0012-strict-modular-monolith.md)
- [ADR 0014: сбор истории циклом, без брокера и Outbox](../adr/0014-history-collection-loop-without-broker.md)
- [Схема БД](../database-schema.md)
- [Развёртывание](../deployment/docker.md)
