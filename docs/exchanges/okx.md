# OKX

V5 API, тип инструментов `SWAP`, SDK JK.OKX.Net 5.8.0. Как это использует код — [ExchangeIntegration](../architecture/modules/exchange-integration.md).

## Символы и имена активов

- Символ вида `PEPE-USDT-SWAP`; множителей в имени нет, монета указывается как есть.
- Свои тикеры (сверено 08.12): `QUANT` → QNT (монета Quant), а `QNT` — акция (у Binance и Bybit это `QNTX`); `ANTHROPIC` → ANT.
- `BB` — BlackBerry (акция), а на Binance и Bybit `BB` — токен. `ON` — акция, как у Bybit.
- `ctValCcy` совпадает с тикером и не заменяет таблицу соответствий (проверено 18.12).
- `OPENAI`: цена pre-IPO контракта в 10 раз ниже, чем у Binance и Bybit, и масштаб OKX меняет перерасчётом (`rebase`), поэтому постоянного множителя нет и пара не сводится.

## Инструменты: состояние, делистинг, тип актива

Источник — `GET /api/v5/public/instruments?instType=SWAP`; он же даёт список допустимых swap-символов и читается каждый цикл.

- `state`: `live`, `rebase`, `suspend`, `preopen`. `rebase` — перерасчёт контракта на корпоративное событие базового актива: цена заморожена. EWY 15.12 в `rebase` давал ложный спред цены 15%.
- Делистинг — непустой `expTime`; у SWAP при делистинге ещё не наблюдался (не проверено).
- `instCategory`: 1 — крипта, 3 — акции и ETF, 4 — сырьё, 5 — форекс, 6 — облигации. Pre-IPO (OPENAI, MOONSHOT, OURA) тоже в категории 3 и отличаются `ruleType = pre_market`.
- SDK: тип инструмента — `OKX.Net.Objects.Public.OKXInstrument`; категория — enum `SymbolCategory` (Crypto 1, Stocks 3, Commodities 4, Forex 5, Bonds 6), а поле `Category` — категория комиссий, не актива. В SDK есть свой enum `InstrumentState`, поэтому тип проекта называется `InstrumentStatus`.

## Текущие данные

- Запрос ставок `funding-rate` возвращает все типы инструментов, поэтому ставки фильтруются по списку SWAP.
- Объём за 24 ч у swap-тикеров: `volCcy24h` в монетах (в SDK — `QuoteVolume`), USD = × последняя цена.
- Открытый интерес — пакетный `public/open-interest`, поле `oiUsd`.
- Лимиты ставки — `maxFundingRate` / `minFundingRate` из `funding-rate`.

## История выплат

- `GET /api/v5/public/funding-rate-history`: не больше 100 записей, от новых к старым. 31 день часовых выплат — до 8 запросов.
- В Shared API SDK закреплённой версии теряется граница `before`; используется прямой метод.
- Разовых ставок за события базового актива, как у Binance, нет (проверено 19.12): в ответе нет `rateType` (поля `formulaType`, `method`, `realizedRate`), а у EWY 15.12 и COST 24.11 нет выплат вне расписания. Событие отражается в обычной ставке: COST 24.11 00:00 — нижний предел −1%.

## Стакан

- `GET /api/v5/market/books` — до 400 уровней на сторону; больше — ошибка. До 5000 даёт только `books-full` со строгим лимитом.
- Количество — в контрактах, а не в монетах: у `BTC-USDT-SWAP` контракт 0,01 BTC. Размер контракта `ctVal` из списка инструментов; у листинга он не меняется.
