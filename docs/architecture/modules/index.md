# Модули FundingMonitor

Каждый бизнес-модуль содержит один проект реализации с вертикальными срезами. `ExchangeIntegration`, `CurrentMarketData` и `HistoricalRates` предоставляют отдельные проекты контрактов. Страница получает статус «Проверено» после сверки с production-кодом и профильными тестами.

| Модуль | Ответственность | Данные | Статус документации |
| --- | --- | --- | --- |
| [ExchangeIntegration](exchange-integration.md) | Доступ к API бирж и нормализация | Без persistence | Проверено 2026-12-07 |
| [CurrentMarketData](current-market-data.md) | Текущие ставки и их актуальность | `current_rates`, Outbox | Проверено 2026-12-07 |
| [HistoricalRates](historical-rates.md) | История выплат и RabbitMQ consumers | `historical_rates` | Проверено 2026-12-07 |
| [Arbitrage](arbitrage.md) | Расчёт возможностей между биржами | Без persistence, кэш истории выплат в памяти | Проверено 2026-12-07 |

Страницы модулей добавляются последовательно после проверки. Общие зависимости описаны в [архитектуре](../index.md), а потоки между несколькими модулями — в [сквозных сценариях](../scenarios.md).
