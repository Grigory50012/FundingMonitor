# Схема базы данных

Одна PostgreSQL 17 database содержит схемы `historical_rates` и `positions`. Каждой владеет свой DbContext (`HistoricalRatesDbContext`, `PositionsDbContext`) с собственными миграциями, model snapshot и таблицей `__EFMigrationsHistory` в этой схеме. Cross-schema queries, foreign keys и EF navigation properties между модулями запрещены.

`CurrentMarketData` хранит текущие котировки в памяти ([ADR 0015](adr/0015-current-market-data-in-memory.md)); его прежнюю схему `current_rates` при каждом запуске удаляет `DatabaseMigrator` (`DROP SCHEMA IF EXISTS current_rates CASCADE`). `Arbitrage` вычисляет результат в памяти и не имеет schema или DbContext. `ExchangeIntegration` не использует persistence. Доступ к данным другого модуля возможен через его `Contracts`, см. [архитектуру](architecture/index.md).

## Исторические ставки

Таблица `historical_rates."HistoricalFundingRates"`:

| Поле | Тип PostgreSQL | Назначение |
| --- | --- | --- |
| `Exchange` | `varchar(32)` | Часть PK |
| `NormalizedSymbol` | `varchar(64)` | Часть PK |
| `FundingTime` | `timestamptz` | Часть PK, время выплаты |
| `FundingRate` | `numeric(20,12)` | Ставка |
| `CollectedOnUtc` | `timestamptz` | Время первого сбора или последнего изменения ставки |
| `IsSpecial` | `boolean` | Разовая ставка за корпоративное событие базового актива (Binance `rateType: Special`), а не фандинг |

Composite PK `(Exchange, NormalizedSymbol, FundingTime)` делает сохранение идемпотентным. Дополнительный индекс — `FundingTime`: чтение выплат за 8 дней для статистики арбитража и очистка старых выплат. Отдельный индекс `(Exchange, NormalizedSymbol)` удалён миграцией `RemoveRedundantSymbolIndex`: эти столбцы — начало первичного ключа, и поиск по ним идёт по PK. Пакетная запись использует параметризованный PostgreSQL `INSERT ... ON CONFLICT ... DO UPDATE`; повторно полученная выплата не создаёт дубль и обновляет `FundingRate`, `IsSpecial` и `CollectedOnUtc`, только если изменились ставка или её тип.

Сбор контракта перечитывает окно за 31 день, а общий запрос Binance приносит последние выплаты всех контрактов; один SQL upsert атомарно сохраняет пакет. При ошибке записи контракт остаётся несобранным и попадает в следующий проход. Пустой результат не требует записи в БД. Первичный ключ также обслуживает стартовый запрос последней выплаты каждого контракта (`GROUP BY` с `max(FundingTime)`).

## Позиции

Таблица `positions."Positions"` — позиции, которые пользователь занёс сам ([Positions](architecture/modules/positions.md), [ADR 0018](adr/0018-manual-positions-module.md)):

| Поле | Тип PostgreSQL | Назначение |
| --- | --- | --- |
| `Id` | `uuid` | PK (UUID v7: по нему записи упорядочены по времени создания) |
| `Symbol` | `varchar(64)` | Монета под общим именем (`PEPE-USDT`) |
| `ShortExchange`, `LongExchange` | `varchar(32)` | Биржи сторон |
| `ShortSymbol`, `LongSymbol` | `varchar(64)` | Символы бирж (`1000PEPE-USDT`) |
| `ShortQuantity`, `LongQuantity` | `numeric(28,12)` | Размер ноги в единицах символа биржи |
| `ShortEntryPrice`, `LongEntryPrice` | `numeric(28,12)` | Средняя цена входа ноги |
| `OpenedAtUtc` | `timestamptz` | Время входа |
| `ClosedAtUtc` | `timestamptz NULL` | Время закрытия; `NULL` — позиция открыта |
| `Note` | `varchar(500) NULL` | Заметка |

Индекс `ClosedAtUtc` обслуживает список открытых позиций. Владельца у записей нет, пока пользователь один.

## Миграции

Исходники миграций и model snapshots находятся в:

- [Миграции HistoricalRates](../src/Modules/HistoricalRates/Persistence/Migrations)
- [Миграции Positions](../src/Modules/Positions/Persistence/Migrations)

Применение из корня репозитория:

```bash
dotnet run --project src/FundingMonitor.DatabaseMigrator
dotnet run --project src/FundingMonitor.ApiHost
```

Вторая команда допустима только после успешного завершения первой. ApiHost не применяет миграции. Первоначальный переход на модульную схему (ADR 0012) использовал baseline migrations без переноса прежних development-данных; повторный запуск migrator безопасен для уже актуальной схемы. При изменении модели новая миграция и snapshot коммитятся вместе с кодом владельца.

Миграция `RemoveHistoricalInbox` удалила таблицу Inbox истории ([ADR 0013](adr/0013-simple-outbox-without-inbox.md)); откат восстанавливает структуру, но не прежний журнал.

Миграции `SimplifyOutbox`, `FlattenOutboxEvent` и `RemoveOutbox` относились к удалённой схеме `current_rates` и удалены вместе с ней 2026-12-09.

Правила изоляции и миграций закреплены в [ADR 0012](adr/0012-strict-modular-monolith.md). Команды проверки БД: [Docker](deployment/docker.md).
