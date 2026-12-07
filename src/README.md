# FundingMonitor Backend

Backend FundingMonitor: .NET 10, ASP.NET Core, EF Core, PostgreSQL, RabbitMQ.

Этот README нужен как быстрый вход в backend-часть проекта. Подробная документация ведётся в `docs/` и Obsidian.

## Команды

```bash
dotnet restore
dotnet build FundingMonitor.sln
dotnet run --project src/FundingMonitor.DatabaseMigrator
dotnet run --project src/FundingMonitor.ApiHost
```

Инфраструктура для локального запуска:

```bash
docker compose up -d --remove-orphans
```

Development API:

```text
Scalar:  https://localhost:5001/scalar
OpenAPI: https://localhost:5001/openapi/v1.json
```

API использует встроенный `Microsoft.AspNetCore.OpenApi`; интерактивная документация отображается через Scalar. Решение и trade-offs описаны в [ADR 0009](../docs/adr/0009-built-in-openapi-and-scalar.md).

## Проекты

- `FundingMonitor.ApiHost` — единый composition root, HTTP pipeline и регистрация модулей.
- `FundingMonitor.DatabaseMigrator` — отдельное применение миграций перед запуском API.
- `FundingMonitor.SharedKernel` — общие примитивы без бизнес-логики.
- `FundingMonitor.Messaging` — транспортная механика без бизнес-контрактов.
- `Modules/ExchangeIntegration` — адаптеры бирж, нормализация и health.
- `Modules/CurrentMarketData` — текущие ставки, актуальность, схема `current_rates` и Outbox.
- `Modules/HistoricalRates` — история выплат, схема `historical_rates`, идемпотентный upsert, RabbitMQ consumers и `HistoricalRates.Contracts` для других модулей.
- `Modules/Arbitrage` — расчёт арбитража через `CurrentMarketData.Contracts` и `HistoricalRates.Contracts`, без persistence.

[`ExchangeIntegration`](../docs/architecture/modules/exchange-integration.md) и [`CurrentMarketData`](../docs/architecture/modules/current-market-data.md) содержат по три среза в одном проекте реализации и отдельный проект контрактов. [`HistoricalRates`](../docs/architecture/modules/historical-rates.md) содержит четыре среза в одном проекте реализации и отдельный проект контрактов. [`Arbitrage`](../docs/architecture/modules/arbitrage.md) содержит один проект со срезами `GetFundingArbitrage` и `GetFuturesArbitrage`. Архитектурные тесты проверяют межмодульные зависимости.

Подробнее: [ADR 0012](../docs/adr/0012-strict-modular-monolith.md).

## Документация

- [Documentation Index](../docs/index.md)
- [Project Overview](../docs/project/overview.md)
- [Architecture](../docs/architecture/index.md)
- [ADR](../docs/adr/index.md)
- [Database Schema](../docs/database-schema.md)
- [Docker Deployment](../docs/deployment/docker.md)
