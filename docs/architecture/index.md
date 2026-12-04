# Архитектура FundingMonitor

FundingMonitor — модульный монолит. Один `FundingMonitor.ApiHost` собирает четыре изолированных бизнес-модуля. Межмодульные зависимости проходят через `Contracts`. Каждый модуль группирует реализацию по сценариям внутри своего проекта.

## Общая карта

```mermaid
flowchart LR
    UI[React frontend] --> Host[ApiHost]
    Host --> EI[ExchangeIntegration]
    Host --> CR[CurrentRates]
    Host --> HR[HistoricalRates]
    Host --> AR[Arbitrage]
    CR[CurrentRates] -->|sync via Contracts| EI[ExchangeIntegration]
    HR[HistoricalRates] -->|sync via Contracts| EI
    AR[Arbitrage] -->|sync via Contracts| CR
    CR -->|Outbox event via RabbitMQ| HR
    CR --> CRS[(current_rates schema)]
    HR --> HRS[(historical_rates schema)]
    EI --> EX[Binance / Bybit / OKX]
    Migrator[DatabaseMigrator] --> CRS
    Migrator --> HRS
```

| Модуль | Ответственность | Состояние |
| --- | --- | --- |
| `ExchangeIntegration` | SDK бирж, нормализация, rate limits и health | Без persistence |
| `CurrentRates` | Сбор, актуальность и выдача текущих ставок | schema `current_rates`, Outbox |
| `HistoricalRates` | Исторический сбор, retry/DLQ, история и APR | schema `historical_rates` |
| `Arbitrage` | Расчёт арбитражных возможностей | Расчёт на запрос |

Подробная карта и статус проверки: [модули](modules/index.md). Межмодульные потоки: [сквозные сценарии](scenarios.md).

## Проекты реализации и контракты

`ExchangeIntegration` и `CurrentRates` содержат один проект реализации и отдельный проект `Contracts` с C#-интерфейсами, DTO и событиями для других модулей. `HistoricalRates` и `Arbitrage` содержат по одному проекту реализации.

`FundingMonitor.SharedKernel` содержит общие примитивы и каталог бирж. Каталог задаёт поддерживаемые биржи, форматы символов и торговые ссылки. `FundingMonitor.Messaging` содержит транспортные абстракции RabbitMQ и формат сообщений. Архитектурные тесты проверяют ссылки между проектами, зависимости сборок, публичные контракты и изоляцию схем базы данных.

## Данные и доставка

`CurrentRates` и `HistoricalRates` используют одну PostgreSQL database, но владеют разными schemas и `DbContext`. Cross-schema queries, foreign keys и EF navigation properties запрещены. Миграции применяет отдельный `FundingMonitor.DatabaseMigrator`; `ApiHost` не изменяет schema при запуске.

`CurrentRates` сохраняет ставки и Outbox event в одной транзакции. Один последовательный dispatcher публикует событие в RabbitMQ и отмечает его обработанным после publisher confirm. `HistoricalRates` повторно запрашивает биржу при каждой доставке и атомарно выполняет history upsert по `(Exchange, NormalizedSymbol, FundingTime)` перед manual ACK. Inbox отсутствует. Гарантия — `at-least-once` с идемпотентным сохранением истории; текущая конфигурация поддерживает один экземпляр backend.

## HTTP

| Метод | Маршрут | Модуль |
| --- | --- | --- |
| GET | `/api/v1/FundingRates` | CurrentRates |
| GET | `/api/v1/History` | HistoricalRates |
| GET | `/api/v1/History/apr-stats` | HistoricalRates |
| GET | `/api/v1/Arbitrage/funding` | Arbitrage |
| GET | `/api/v1/Arbitrage/futures` | Arbitrage |
| GET | `/api/v1/exchanges/health` | ExchangeIntegration |
| GET | `/health` | ApiHost health checks |

В Development доступны `/openapi/v1.json` и `/scalar`. Frontend отображает рассчитанные backend значения APR, spread и freshness, а также выполняет клиентские фильтрацию и сортировку.

## Связанные документы

- [Принципы разработки backend](backend-principles.md)
- [Модули](modules/index.md)
- [Сквозные сценарии](scenarios.md)
- [ADR 0012: строгий модульный монолит](../adr/0012-strict-modular-monolith.md)
- [ADR 0013: простой Outbox без Inbox](../adr/0013-simple-outbox-without-inbox.md)
- [Схема БД](../database-schema.md)
- [Развёртывание](../deployment/docker.md)
