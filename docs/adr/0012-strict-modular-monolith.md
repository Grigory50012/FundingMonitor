# ADR 0012: Строгий модульный монолит с изолированными слоями и данными

**Статус**: Принято
**Дата**: 2026-09-06

Доставка уточнена [ADR 0013](0013-simple-outbox-without-inbox.md): Inbox и lease Outbox удалены; текущий поток использует атомарный upsert истории и один экземпляр backend. Описание ниже сохраняет исходное решение. С 2026-12-08 брокер, Outbox и проект `FundingMonitor.Messaging` удалены ([ADR 0014](0014-history-collection-loop-without-broker.md)): `HistoricalRates` читает активные контракты через `CurrentMarketData.Contracts`. С 2026-12-09 `CurrentMarketData` хранит котировки в памяти и schema `current_rates` удалена ([ADR 0015](0015-current-market-data-in-memory.md)). С 2026-12-09 `Arbitrage` считает пары один раз на обновление котировок, а не на каждый запрос ([ADR 0016](0016-arbitrage-computed-once-per-quotes.md)). Абзацы ниже с датами описывают состояние модулей на ту дату; текущее устройство — в [архитектуре](../architecture/index.md).
**Заменяет**: [ADR 0011](0011-module-first-modular-monolith.md)

## Контекст

ADR 0011 сгруппировал backend-код по `CurrentRates` и `HistoricalRates` внутри общих проектов `Core`, `Application`, `Infrastructure` и `Api`. Это улучшило навигацию, но не создало compile-time isolation: модули продолжают использовать общий `FundingMonitorDbContext`, общие exchange clients и публично доступные внутренние типы.

Проект ожидает дальнейшее развитие арбитража, интеграций с биржами и процессов сбора. Пока development-данные можно пересоздать, строгие границы дешевле ввести до роста количества use cases и межмодульных зависимостей.

## Решение

Backend остаётся одним deployable приложением, но разделяется на четыре бизнес-модуля:

- `ExchangeIntegration` — SDK и API бирж, rate limits, нормализация и health;
- `CurrentRates` — сбор, актуальность и хранение текущих ставок;
- `HistoricalRates` — исторический сбор, RabbitMQ consumers, retry/DLQ и APR;
- `Arbitrage` — расчёт и выдача арбитражных возможностей.

С 2026-11-26 [`ExchangeIntegration`](../architecture/modules/exchange-integration.md) использует один проект реализации с тремя срезами и отдельный `ExchangeIntegration.Contracts`. `ApiHost` регистрирует модуль, а потребители ставок подключают контракт.

С 2026-11-25 `Arbitrage` использует один проект с вертикальным срезом [GetOpportunities](../architecture/modules/arbitrage.md). У модуля один HTTP-сценарий и одна межмодульная зависимость, `CurrentRates.Contracts`. `ApiHost` подключает модуль напрямую. С 2026-12-06 добавлена вторая зависимость, `HistoricalRates.Contracts`, для спреда по прошлым выплатам.

`CurrentRates` содержит три вертикальных среза в одном проекте реализации. `ApiHost` подключает модуль, а `DatabaseMigrator` использует его регистрацию БД. Остальные модули подключают только [`CurrentRates.Contracts`](../architecture/modules/current-market-data.md).

С 2026-12-07 модуль `CurrentRates` называется [`CurrentMarketData`](../architecture/modules/current-market-data.md): кроме ставок он хранит цены, объём и открытый интерес. Schema `current_rates` и RabbitMQ exchange `current-rates.events` сохранили прежние имена. В остальном тексте ADR сохранено прежнее имя модуля.

[`HistoricalRates`](../architecture/modules/historical-rates.md) содержит четыре вертикальных среза в одном проекте. `ApiHost` регистрирует модуль, а `DatabaseMigrator` подключает его БД. Для получения событий сбора модуль использует `FundingRateChangedIntegrationEvent` из `CurrentRates.Contracts`.

Межмодульные ссылки разрешены только на согласованные проекты `Contracts`. Правило защищается `ProjectReference` и архитектурными тестами.

`FundingMonitor.SharedKernel` содержит только стабильные общие domain primitives. Техническая RabbitMQ-механика размещается отдельно в `FundingMonitor.Messaging` и не содержит business contracts.

`FundingMonitor.ApiHost` является единым composition root и подключает модули через их точки регистрации. HTTP routes, единый `/openapi/v1.json` и `/scalar` сохраняются.

## Данные

Используется одна PostgreSQL database, но данные изолируются по schemas:

- `current_rates` принадлежит `CurrentMarketDataDbContext` и содержит current rates и Outbox;
- `historical_rates` принадлежит `HistoricalRatesDbContext` и содержит history и Inbox.

Каждый context имеет собственную `__EFMigrationsHistory` в своей schema. Cross-schema queries, foreign keys и EF navigation properties запрещены.

`Arbitrage` рассчитывает пары на каждый запрос из ставок `CurrentRates`. `ExchangeIntegration` остаётся stateless, пока не появится конкретный сценарий persistence.

Устаревшие development-данные не переносятся. Новые module migrations создают clean baseline. Миграции применяет отдельное console application `FundingMonitor.DatabaseMigrator`; `ApiHost` не изменяет database schema при запуске.

## Коммуникация

`CurrentRates` и `HistoricalRates` синхронно получают внешние данные через `ExchangeIntegration.Contracts`.

`Arbitrage` синхронно читает актуальные ставки через `CurrentRates.Contracts` и прошлые выплаты через `HistoricalRates.Contracts` (с 2026-12-06), не обращаясь к чужой schema.

Связь `CurrentRates -> HistoricalRates` становится event-driven:

```text
CurrentRates transaction
-> FundingRateChangedIntegrationEvent in Outbox
-> RabbitMQ publisher confirm
-> per-exchange HistoricalRates queue
-> Inbox check
-> history + Inbox transaction
-> manual ACK
```

Inbox подавляет redelivery одного `EventId`, но разные бизнес-события для одной пары не дедуплицируются. Сохраняются independent per-exchange worker pools, retry, DLQ и at-least-once processing.

## Frontend

Frontend остаётся единым React/Vite application. Feature-каталоги выравниваются по `current-rates`, `historical-rates`, `arbitrage` и `exchange-health`. Backend остаётся владельцем APR, spread, freshness и других business calculations.

## Последствия

Преимущества:

- границы модулей защищают отдельные сборки контрактов и архитектурные тесты;
- каждый модуль владеет своим API и persistence;
- exchange SDK больше не связывают доменные модели current и historical flows;
- Outbox закрывает потерю события между PostgreSQL commit и RabbitMQ publish;
- модуль можно развивать и при необходимости извлекать без доступа к чужим internals.

Недостатки:

- отдельные проекты контрактов требуют контроля совместимости типов для потребителей;
- правила границ требуют постоянной защиты architecture tests.

## Альтернативы

### Одна implementation assembly и Contracts на модуль

Первоначально решение предусматривало отдельные проекты слоёв. При переносе на вертикальные срезы эту альтернативу приняли для `CurrentRates` и `ExchangeIntegration`. Их реализация собрана в одном проекте, а межмодульные контракты защищены границами сборок.

### Полные слои только для сложных модулей

Уменьшает количество пустых проектов, но создаёт несимметричную структуру и неодинаковые правила для модулей. Не выбрано ради предсказуемого масштабирования solution.

### Сохранить ADR 0011 без дальнейшего разделения

Сохраняет простоту текущей структуры, но оставляет общий `DbContext`, общий infrastructure project и возможность прямых зависимостей между бизнес-областями.

### Начать с микросервисов

Не выбрано: независимое масштабирование и deployment модулей сейчас не требуются, а operational complexity распределённой системы не оправдана.
