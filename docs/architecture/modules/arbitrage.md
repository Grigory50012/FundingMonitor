# Arbitrage

Модуль рассчитывает межбиржевые возможности на основе котировок `ICurrentRatesModule`. `ApiHost` подключает проект `FundingMonitor.Arbitrage` через `AddArbitrageModule`.

На каждый HTTP-запрос модуль читает текущие котировки. Общий отбор оставляет активные котировки с положительными `bid` и `ask` при `bid <= ask`, наблюдавшиеся в пределах `FundingArbitrage.MaxRateAgeMinutes` (по умолчанию 5 минут). Затем модуль строит пары разных бирж для одного символа. Оба среза поддерживают поиск по полному символу или базовому активу без учёта регистра. При фильтрации по биржам обе стороны должны входить в выбранный набор. Неизвестная биржа или отрицательный порог возвращают `400 Bad Request`.

## GetFundingArbitrage

`GET /api/v1/Arbitrage/funding` оставляет пары с известными ставками, положительными интервалами и ближайшими выплатами в будущем. Биржа с более высоким APR становится Short. При равенстве используется порядок идентификаторов бирж. Ответ включает время ближайшей выплаты по каждой бирже и сортируется по убыванию разницы APR.

- `minAprPercent` задаёт включительный минимум разницы APR.
- `maxAdversePriceSpreadPercent` ограничивает отрицательный ценовой спред. При нуле проходят нулевой и положительный спреды.
- `sameFundingIntervalOnly=true` оставляет пары с одинаковыми интервалами выплат.

## GetFuturesArbitrage

`GET /api/v1/Arbitrage/futures` выбирает направление сделки с большим `BidShort − AskLong` и возвращает пары с положительным спредом по убыванию процентного спреда. Оба среза рассчитывают процент относительно средней цены между `BidShort` и `AskLong`.

В ответе фьючерсов `aprSpread` равен `APR Short − APR Long`. Отрицательное значение означает расход, а `null` означает, что для одной из сторон неизвестна ставка или положительный интервал.

- `minPriceSpreadPercent` задаёт включительный минимум процентного спреда.
- `maxAdverseAprPercent` пропускает пары с известным `aprSpread >= -maxAdverseAprPercent`. Если лимит опущен, пары с неизвестным APR остаются в выдаче.

## Где смотреть код

- [HTTP-вход](../../../src/Modules/Arbitrage/ArbitrageController.cs)
- [Отбор котировок и построение пар](../../../src/Modules/Arbitrage/ArbitrageQuotes.cs)
- [Расчёт фандинга](../../../src/Modules/Arbitrage/GetFundingArbitrage/FundingArbitrageDetector.cs)
- [Расчёт фьючерсов](../../../src/Modules/Arbitrage/GetFuturesArbitrage/GetFuturesArbitrageHandler.cs)
