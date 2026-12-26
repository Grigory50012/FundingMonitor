# HistoricalRates

`HistoricalRates` каждые 10 секунд находит контракты, у которых в истории не хватает последней выплаты, запрашивает их историю funding rates через `ExchangeIntegration`, сохраняет её идемпотентным upsert и предоставляет HTTP API истории. Модуль владеет schema `historical_rates` и не читает таблицы `CurrentMarketData`: список контрактов он получает через `ICurrentMarketDataModule`.

## Сценарии и границы

```mermaid
flowchart LR
    CM[CurrentMarketData.Contracts] -->|активные контракты| C[CollectHistoricalRates]
    C --> EI[ExchangeIntegration.Contracts]
    C -->|upsert| DB[(historical_rates)]
    HTTP[HTTP client] --> H[GetHistory]
    H --> DB
    R[CleanupHistoricalRates] -->|удаление старых выплат| DB
    A[Arbitrage] --> P[GetFundingPayments / HistoricalRates.Contracts]
    P --> DB
```

| Каталог | Главное содержимое |
| --- | --- |
| `GetHistory` | HTTP-выдача истории с фильтрами |
| `CollectHistoricalRates` | Цикл сбора, расписание «что пора собрать», чтение и сохранение окна истории |
| `CleanupHistoricalRates` | Расписание и удаление старых выплат |
| `GetFundingPayments` | `IHistoricalRatesModule` для других модулей: выплаты всех контрактов за период `[since, until]` и `Version`, которая растёт при каждом изменении сохранённых выплат (хранится в памяти, `HistoryVersion`) |
| `Persistence` | Общие DbContext, миграции и `IHistoricalRatesRepository`: запись выплат, последняя выплата каждого контракта и один метод чтения `GetPaymentsAsync(PaymentsQuery)` для обоих срезов |

Срезы находятся в одном проекте `FundingMonitor.HistoricalRates`. Другим модулям история доступна только через `FundingMonitor.HistoricalRates.Contracts` (`IHistoricalRatesModule`, `FundingPaymentView`); сейчас его читает `Arbitrage`. `ApiHost` регистрирует модуль целиком, а `DatabaseMigrator` подключает только БД. Сбор обращается к биржам через `ExchangeIntegration.Contracts`, а к текущим ставкам — через `CurrentMarketData.Contracts`. Решение и его альтернативы описаны в [ADR 0014](../../adr/0014-history-collection-loop-without-broker.md).

## Сбор истории

`HistoryCollectionBackgroundService` каждые 10 секунд (`PassInterval`) читает активные контракты через `ICurrentMarketDataModule` и для каждой биржи запускает свой проход, если у неё есть контракты к сбору. Проверка только читает котировки в памяти, поэтому частая проверка ничего не стоит, а проход начинается через секунды после выплаты: дашборд перечитывает историю в HH:01, и проход Bybit и OKX (около 30 с) должен закончиться до этого. У Binance последние выплаты всех контрактов сохраняет один [общий запрос](#общий-запрос-binance) в начале прохода. Проход биржи, который ещё не закончился, при следующей проверке не запускается повторно, а остальные биржи его не ждут. Внутри прохода одновременно выполняется не больше `HistoricalDataCollectionOptions:DefaultConcurrencyPerExchange` запросов (по умолчанию 10); значение должно быть больше 0.

```mermaid
sequenceDiagram
    participant T as HistoryCollectionBackgroundService
    participant CM as ICurrentMarketDataModule
    participant S as HistoryCollectionSchedule
    participant B as BulkPaymentsCollector
    participant H as HistoricalRatesCollector
    participant EI as ExchangeIntegration.Contracts
    participant DB as historical_rates
    T->>DB: При старте: последняя выплата каждого контракта
    T->>S: Seed
    loop Каждые 10 секунд
        T->>CM: Активные контракты
        T->>S: SelectDue(биржа)
        T->>B: CollectAsync(exchange, контракты), только Binance
        B->>EI: Последние выплаты всех контрактов
        B->>DB: Atomic batch upsert
        T->>S: RecordBulk: закрыт, не опубликован или нужно всё окно
        par Остальные контракты, до N запросов одновременно
            T->>H: CollectAsync(exchange, symbol)
            H->>EI: История за 31 день
            EI-->>H: HistoricalRatePoint[]
            H->>DB: Atomic batch upsert
            H-->>T: Время последней выплаты
            T->>S: RecordSuccess / RecordFailure
        end
    end
```

**Что пора собрать** решает `HistoryCollectionSchedule`. Последняя наступившая выплата контракта — `NextFundingTime − FundingIntervalHours`. Контракт ждёт сбора, если в истории нет выплаты не раньше этого момента с допуском в минуту (биржи ставят время выплаты с разбросом в миллисекунды) или истории по нему ещё нет. У контракта без известного интервала сравнивать не с чем, и его история обновляется раз в 8 часов; после неудачного чтения он повторяется по обычной растущей паузе, а не через 8 часов. Последняя сохранённая выплата каждого контракта читается из базы один раз при старте (`GetLatestPaymentsAsync`) и дальше хранится в памяти.

<a id="общий-запрос-binance"></a>**Общий запрос Binance.** В 00:00, 08:00 и 16:00 UTC выплата приходит сразу у 776 контрактов, а лимит биржи — 500 запросов истории за 5 минут, поэтому до 2026-12-26 проход длился 310 секунд. Теперь, если выплату ждут хотя бы два контракта, проход сначала спрашивает последние выплаты всех контрактов одним запросом (`IExchangeBulkHistoryModule`, `BulkPaymentsCollector`) и сразу их сохраняет. Дальше `RecordBulk` решает по каждому контракту:

- **закрыт** — не хватало только этой выплаты, а всё окно читалось меньше суток назад (`FullReadInterval`);
- **не опубликован** — окно полное, но выплаты в ответе нет: повтор по обычной растущей паузе;
- **нужно всё окно** — новый контракт, пропуск больше одной выплаты, окно не читалось сутки или с запуска приложения. Такой контракт в том же проходе читает 31 день отдельным запросом.

Поэтому первый проход после запуска и один проход в сутки по-прежнему длятся около 5 минут, но свежие выплаты к этому времени уже в базе. Если общий запрос не удался, все контракты читаются по одному. У Bybit и OKX такого запроса нет, их проходы занимают 10–35 секунд.

**Окно.** Сбор по одному контракту запрашивает всю историю за последний 31 день (`HistoricalRatesCollector.HistoryDays`): 30 дней, которые показывает фронтенд, и выплата перед ними. Глубина задана в коде, а не в настройках: окно должно помещаться в одну страницу Binance. Поэтому пропуск в любом месте окна, например после недоступности биржи или остановки приложения, закрывается следующим таким чтением: у Bybit и OKX — при следующей выплате, у Binance — не позже чем через сутки. Так же подхватывается ставка, которую биржа изменила задним числом. Как шлюзы читают окно постранично, описано в [ExchangeIntegration](exchange-integration.md).

**Запись.** Batch upsert по `(Exchange, NormalizedSymbol, FundingTime)` атомарно вставляет новые точки, а существующую строку обновляет (`FundingRate`, `IsSpecial` и `CollectedOnUtc`), только если биржа изменила ставку или её тип. Поэтому повторное чтение всего окна не перезаписывает неизменённые строки и не нагружает VACUUM. Пустой ответ не выполняет SQL.

**Разовые ставки.** У TradFi-контрактов Binance бывают разовые ставки (`rateType: Special`) — корректировка на корпоративное событие базового актива (дивиденд, распределение ETF), а не фандинг. Они хранятся вместе с обычными выплатами с признаком `IsSpecial`: время у них своё (EWY 15.12: обычная выплата 01:00:00.001, разовая 01:00:01.002), поэтому строки не конфликтуют. Признак отдают и `GET /api/v1/History` (`isSpecial`), и `FundingPaymentView`; статистику по ним не считают ни `Arbitrage`, ни фронтенд. Строки, собранные до появления признака (миграция `AddSpecialRateFlag`, 2026-12-19), помечаются при следующем чтении всего 31-дневного окна. У Bybit и OKX разовых выплат нет — [заметки по биржам](../../exchanges/binance.md#история-выплат).

## Повторы и паузы

Отдельной очереди повторов нет: несобранный контракт остаётся «ждущим» и попадает в один из следующих проходов.

- **Выплата ещё не опубликована.** Биржа ответила, но нужной выплаты в ответе нет. Контракт повторяется через 1 минуту, затем пауза удваивается до часа. Так ведут себя, например, контракты на акции Binance: биржа указывает часовой интервал, а платят они только в часы работы биржи акций.
- **Ошибка по контракту** (таймаут, сеть, неверный символ) — та же растущая пауза от 1 минуты до часа.
- **Ошибка всей биржи** (`Exchange.RateLimited`, `GeoRestricted`, `AccessDenied`, `Authentication`) останавливает проход и ставит биржу на паузу на 15 минут, когда её подтвердил второй контракт в том же проходе. Иначе, например, при гео-блокировке Binance каждый проход тратил бы лимит запросов на заведомо неудачные запросы. Первая такая ошибка считается ошибкой контракта: если один контракт постоянно отвечает, например, 403, он откладывается сам, а остальные контракты биржи собираются. Настоящий лимит или блокировка при параллельных запросах почти сразу задевает второй контракт.

Пауза относится к выплате, которую контракт ждал: когда наступает следующая выплата, контракт собирается сразу, без остатка паузы. Когда биржа возвращает ошибку, сборщик сохраняет её код во вложенном исключении `HistoricalRatesCollector.ExchangeRequestException`; по коду цикл отличает ошибку биржи от ошибки контракта.

**Логи.** Каждый непустой проход пишет итог по бирже на уровне `Information`: сколько контрактов ждали сбора, сколько собрано, сколько ещё не опубликовано и сколько с ошибкой. Общий запрос пишет отдельную строку: сколько выплат сохранено и скольким контрактам нужно всё окно; если выплаты не удалось сохранить — `Warning`. Пауза биржи — `Warning` с кодом ошибки. Ошибка по контракту — `Debug`, а когда пауза контракта дошла до часа — `Warning` («не собирается дольше часа»). Ошибка чтения контрактов или стартового чтения истории пропускает проход с `Warning`; следующий проход через 10 секунд.

При остановке приложения идущие запросы отменяются и ничего не записывают; после запуска цикл найдёт пропущенное сам.

## Чтение истории

Срез `GetHistory` объединяет HTTP-обработчик и DTO. Действие контроллера формирует `PaymentsQuery` (символ, биржи, `from`), читает выплаты тем же методом репозитория, что и `GetFundingPayments`, сортирует их от новых к старым и преобразует в ответ. `PaymentsQuery` включает обе границы периода; не заданная граница оставляет период открытым с этой стороны, а без символа и бирж читаются все контракты.

```mermaid
sequenceDiagram
    participant User as HTTP client
    participant C as HistoryController
    participant R as HistoricalRatesRepository
    participant DB as historical_rates.HistoricalFundingRates
    User->>C: GET /api/v1/History?symbol=...
    C->>R: GetPaymentsAsync(query)
    R->>DB: symbol + exchanges? + from?
    DB-->>R: Выплаты в диапазоне
    R-->>C: HistoricalFundingRate[]
    C-->>User: HistoricalFundingRateDto[], newest first
```

`symbol` обязателен. `exchanges` ограничивает выборку указанными биржами. Символ без дефиса (`BTC`) или неизвестная биржа возвращают `400 Bad Request` с ошибкой под именем параметра. `from` — начало периода включительно; без него отдаётся вся хранимая история. Конец периода — текущий момент. Ограничения по числу строк нет: объём истории символа ограничен сроком хранения (90 дней почасовых выплат — 2160 строк на биржу). Результат сортируется от новых выплат к старым.

Frontend запрашивает 31 день (`from` = сейчас − 31 день): самый длинный период графика и окно APR — 30 дней, плюс день, чтобы была известна выплата перед окном. История каждой биржи запрашивается отдельно, под символом этой биржи.

## APR по периодам

Backend не рассчитывает исторический APR. Frontend получает выплаты через `GET /api/v1/History` (отдельный запрос на каждую биржу), откладывает разовые ставки (`isSpecial`) и по обычным выплатам считает APR за скользящие окна 1, 2, 3, 7, 14, 21 и 30 дней: `Sum(FundingRate) × 100 × 365 / days` по выплатам в интервале `(now − days, now]`. Подробности — в [ADR 0007](../../adr/0007-apr-calculation-methodology.md).

## Очистка истории

Срез `CleanupHistoricalRates` запускает фоновую очистку ежедневно в `HistoricalRatesCleanup:RunAtMoscowTime`. В конфигурации ApiHost это 04:00 по Москве (UTC+3). Сервис удаляет одним запросом выплаты с `FundingTime` раньше текущего времени минус `RetentionDays` (90 дней). Записи ровно на границе остаются. Сервис пишет в лог число удалённых записей или ошибку очистки.

## Основные файлы и проверки

- [Цикл сбора](../../../src/Modules/HistoricalRates/CollectHistoricalRates/HistoryCollectionBackgroundService.cs) и [расписание «что пора собрать»](../../../src/Modules/HistoricalRates/CollectHistoricalRates/HistoryCollectionSchedule.cs)
- [Сбор окна одного контракта](../../../src/Modules/HistoricalRates/CollectHistoricalRates/HistoricalRatesCollector.cs) и [последних выплат всех контрактов](../../../src/Modules/HistoricalRates/CollectHistoricalRates/BulkPaymentsCollector.cs)
- [Repository и upsert](../../../src/Modules/HistoricalRates/Persistence/HistoricalRatesRepository.cs)
- [Выдача истории](../../../src/Modules/HistoricalRates/GetHistory/HistoryController.cs)
- [Проверка `/health` по базе](../../../src/Modules/HistoricalRates/CheckHealth/HistoryDatabaseHealthCheck.cs) (`history-database`): `Unhealthy`, если база истории не отвечает
- [Очистка истории](../../../src/Modules/HistoricalRates/CleanupHistoricalRates/HistoricalRatesCleanupService.cs) · тесты [расписания](../../../tests/FundingMonitor.HistoricalRates.UnitTests/CleanupHistoricalRates/HistoricalRatesCleanupServiceTests.cs) и [удаления](../../../tests/FundingMonitor.HistoricalRates.IntegrationTests/CleanupHistoricalRates/HistoricalRatesCleanupServiceTests.cs)
- Unit tests [расписания](../../../tests/FundingMonitor.HistoricalRates.UnitTests/CollectHistoricalRates/HistoryCollectionScheduleTests.cs) и [цикла](../../../tests/FundingMonitor.HistoricalRates.UnitTests/CollectHistoricalRates/HistoryCollectionBackgroundServiceTests.cs) и [integration tests](../../../tests/FundingMonitor.HistoricalRates.IntegrationTests/Persistence/HistoricalPersistenceTests.cs)

См. также [сквозные сценарии](../scenarios.md), [схему БД](../../database-schema.md), [ADR 0014](../../adr/0014-history-collection-loop-without-broker.md).
