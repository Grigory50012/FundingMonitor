# Индекс документации FundingMonitor

Это главный вход в документацию проекта. Используй его и в Obsidian, и при чтении файлов в GitHub.

## Проект

| Страница | Для чего |
| --- | --- |
| [Overview](project/overview.md) | Цели, scope и границы проекта |
| [Glossary](project/glossary.md) | Термины проекта |
| [Backlog](project/backlog.md) | Что планируется сделать и что отложено |

## Техническая документация

| Раздел | Для чего |
| --- | --- |
| [Architecture](architecture/index.md) | Архитектура backend/frontend, data flow, deployment view |
| [Modules](architecture/modules/index.md) | Границы и внутренние сценарии бизнес-модулей |
| [Exchanges](exchanges/index.md) | Особенности API Binance, Bybit и OKX, проверенные на живых данных |
| [Cross-module scenarios](architecture/scenarios.md) | Потоки между модулями, PostgreSQL и биржами |
| [ADR](adr/index.md) | Architecture Decision Records |
| [Database Schema](database-schema.md) | Таблицы, индексы, миграции, performance notes |
| [Logging](deployment/logging.md) | Локальные JSONL-журналы, хранение и диагностика |
| [Docker Deployment](deployment/docker.md) | PostgreSQL через Docker Compose |
| [Frontend Components](frontend/components/index.md) | Frontend-структура и component map |

## README входные точки

- [Root README](../README.md)
- [Backend README](../src/README.md)
- [Frontend README](../frontend/FundingMonitor.Web/README.md)
- [Contributing](../CONTRIBUTING.md)

## API endpoints

| Method | Path | Query params |
| --- | --- | --- |
| GET | `/api/v1/History` | `symbol`, `exchanges?`, `from?` |
| GET | `/api/v1/OrderBook` | `exchange`, `symbol` |
| GET | `/api/v1/Arbitrage/funding` | `symbol?`, `exchanges?`, `minAprPercent?`, `maxAdversePriceSpreadPercent?`, `sameFundingIntervalOnly?`, `minVolume24hUsd?`, `assetType?` |
| GET | `/api/v1/Arbitrage/futures` | `symbol?`, `exchanges?`, `minPriceSpreadPercent?`, `maxAdverseAprPercent?`, `minVolume24hUsd?`, `assetType?` |
| GET | `/api/v1/Arbitrage/coins` | none |
| GET | `/api/v1/Arbitrage/funding/pair` | `symbol`, `shortExchange`, `longExchange`, `shortSymbol?`, `longSymbol?` |
| GET | `/api/v1/Positions` | `status?` (`open` или `closed`) |
| GET, PUT, DELETE | `/api/v1/Positions/{id}` | none |
| POST | `/api/v1/Positions` | none |
| POST | `/api/v1/Positions/{id}/close` | none |
| GET | `/api/v1/Coins/{coin}/icon` | `assetType?` (`crypto` по умолчанию, `stock`, `commodity`, `other`) |
| GET | `/health` | none |

## Когда обновлять документацию

Обновляй документацию вместе с кодом, если меняются:

- API contract;
- структура frontend/backend;
- схема базы данных;
- deployment workflow;
- архитектурное решение;
