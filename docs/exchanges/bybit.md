# Bybit

V5 API, категория `linear`, SDK Bybit.Net 7.8.0. Как это использует код — [ExchangeIntegration](../architecture/modules/exchange-integration.md).

## Символы и имена активов

- Множитель и в префиксе, и в суффиксе: `1000PEPE`, `SHIB1000`, `1000NEIROCTO` → NEIRO ×1000.
- Свои тикеры (сверено 08.12): `PUMPFUN` → PUMP, `SOLAYER` → LAYER, `RAYDIUM` → RAY, `LUNA2` → LUNA, `NESA` → NES, `PLAYSOUT` → PLAY, `BROCCOLI` → BROCCOLI714, `SKYAI1` → SKYAI, `NOKIA` → NOK, `GIGADEVICE` → GIGADEV.
- Акции часто с суффиксом `STOCK`: `AMDSTOCK`, `CATSTOCK`, `CSTOCK` (Citigroup), `CVXSTOCK`, `FORMSTOCK`. Но не всегда: `ON` — акция ON Semiconductor, а `C`, `CVX`, `FORM` без суффикса — монеты.
- `baseCoin` совпадает с тикером и не заменяет таблицу соответствий (проверено 18.12).

## Инструменты: состояние, делистинг, тип актива

Источник — `GET /v5/market/instruments-info?category=linear`, до 1000 на страницу, по `nextPageCursor`.

- **Без параметра `status` возвращает только `Trading`** (950 символов на 18.12). `PreLaunch` нужно запрашивать отдельно (6 символов, среди них pre-IPO OPENAI, MOONSHOT, OURA с `symbolType = stock`).
- В `tickers` ровно символы `Trading` и `PreLaunch`; остановленные (`Settling`, `Delivering`, `Closed`) туда не попадают (проверено 18.12).
- Делистинг — ненулевой `deliveryTime` у бессрочного контракта при `status = Trading`. Проверено 18.12: AEON, AIOZ, RESOLV, SOPH, SOSO — расчёт 19.12 09:00 UTC.
- `symbolType` (18.12): пусто, `innovation`, `adventure` (это всё крипта), `stock`, `ETF`, `xStocks`, `commodity`, `forex`.
- SDK: `GetLinearInverseSymbolsAsync(category, symbol, baseAsset, status, symbolType, limit, cursor)`; имя символа — `item.Name`.

## Текущие данные

- Один запрос `GET /v5/market/tickers?category=linear` даёт ставку, интервал, следующую выплату, bid/ask, объём и открытый интерес.
- `openInterestValue` — лонги и шорты вместе, вдвое больше, чем показывают сайт Bybit и другие биржи. Одна сторона — `singleOpenInterestValue`.
- `fundingCap` — один лимит на обе стороны; нижний лимит = −cap.
- **Сразу после выплаты `fundingRate` около минуты равен базовой процентной ставке, а не прогнозу.** Ещё нет ни одного замера премии за новый интервал, поэтому ставка = процентная составляющая: 0,01% за 8 ч, у часового контракта 0,00125%. Затем приходит настоящий прогноз. Проверено 24.12, INITUSDT (1 ч): до 19:00 MSK −0,42919%; с 19:00:08 до 19:01:01 — 0,00125%; с 19:01:05 — −0,283535%. `nextFundingTime` переключился на следующую выплату к 19:00:08 (Binance — к 19:00:03). Код в это время показывает прошлый прогноз (`BybitForecastHold`).

## История выплат

- `GET /v5/market/funding/history`: не больше 200 записей, от новых к старым. Больший `limit` молча урезается до 200.
- Общий клиент `CryptoExchange.Net` (Shared API) отбрасывает запись на границе диапазона: полная страница выглядит неполной, и постраничное чтение обрывается. Используется прямой V5-запрос.
- Разовых ставок под корпоративные события, как `Special` у Binance, нет: у EWY 15.12 событие отразилось только падением цены (проверено по EWY; на других бумагах не проверено).

## Стакан

- `GET /v5/market/orderbook` для `linear` — до 1000 уровней на сторону; цена запроса не зависит от глубины.
- На неизвестный символ стакан и история отвечают HTTP 200 и кодом 10001 `params error: Symbol Invalid` (проверено 26.12, NOPEXUSDT).

## Цены TradFi

- Цена акций может долго отличаться от индекса перед событием базового актива: EWY 14–15.12 на 3–12% ниже индекса при ставке −2,5% — рынок закладывал дивиденд, который Binance позже списал разовой ставкой.
