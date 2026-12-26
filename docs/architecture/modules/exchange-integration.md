# ExchangeIntegration

`ExchangeIntegration` скрывает различия API Binance, Bybit и OKX. Модуль возвращает нормализованные текущие и исторические ставки, а по запросу — стакан заявок. Доступность биржи видна по данным: у каждой котировки есть время последнего обновления, по нему таблица предупреждает об устаревших данных, а `CurrentMarketData` убирает котировки старше 5 минут. Отдельной проверки доступности бирж нет. Он не сохраняет данные и не рассчитывает APR.

## Проекты и срезы

```mermaid
flowchart LR
    CR[CurrentMarketData / CollectCurrentMarketData] -->|IExchangeMarketDataModule| C[Contracts]
    HR[HistoricalRates / CollectHistoricalRates] -->|IExchangeMarketDataModule, IExchangeBulkHistoryModule| C
    OB[CurrentMarketData / GetOrderBook] -->|IExchangeOrderBookModule| C
    C --> R[ExchangeMarketDataModule]
    R --> N[GetCurrentRates]
    R --> F[GetHistoricalRates]
    R --> B[GetOrderBook]
    N --> G[Gateways]
    F --> G
    B --> G
    G --> EX[Binance / Bybit / OKX SDK]
```

| Проект или папка | Главное содержимое |
| --- | --- |
| `Contracts` | `IExchangeMarketDataModule`, `CurrentRates`, `CurrentRateSnapshot`, `HistoricalRatesRequest`, `HistoricalRatePoint`; `IExchangeBulkHistoryModule`; `IExchangeOrderBookModule`, `OrderBookSnapshot`, `OrderBookLevel` |
| `GetCurrentRates` | Получение текущих ставок и нормализация котировок |
| `GetHistoricalRates` | Получение истории финансирования |
| `GetOrderBook` | Стакан заявок одного символа по запросу |
| `Gateways` | Общие части шлюзов; классификация сбоев и причина для журнала — `ExchangeFailure` |

Три среза находятся в проекте `FundingMonitor.ExchangeIntegration`. `ApiHost` подключает этот проект через `AddExchangeIntegrationModule`. `CurrentMarketData` и `HistoricalRates` ссылаются на отдельный `FundingMonitor.ExchangeIntegration.Contracts`. Шлюзы и клиенты SDK регистрируются в проекте реализации. Для неподдерживаемой биржи маршрутизация возвращает ошибку `Exchange.NotSupported`.

При регистрации каждый REST-клиент задаёт своё окружение. Общие настройки HTTP, синхронизации времени, лимитера, кэша и диагностики задаёт `CreateRestOptions` на базе `RestExchangeOptions` из SDK.

У каждой биржи один `partial`-класс в namespace `FundingMonitor.ExchangeIntegration.Gateways`. Части класса лежат в подпапках `Gateways` соответствующих срезов.

Чтобы добавить биржу, опишите её в `ExchangeCatalog` и зарегистрируйте клиент SDK и шлюз в `AddExchangeIntegrationModule`. В каталоге задаются имя биржи, формат USDT-символа и торговая ссылка. Разбор ответов и кодов ошибок конкретного API находится в шлюзе. Сборщик текущих ставок и HTTP-фильтры берут список бирж из каталога через `ExchangeId`; цикл истории берёт биржи из активных котировок. Тест регистрации проверяет, что каждой бирже каталога соответствует один шлюз.

Перед подключением биржи изучите, как она называет активы, иначе арбитраж не сведёт её котировки с другими биржами или сведёт разные активы. Выгрузите все её активные символы и сравните с листингами остальных бирж по цене за одну монету. Что искать:

- множитель в начале или в конце тикера (`1000PEPE`, `SHIB1000`);
- свои тикеры для известных монет (`PUMPFUN` вместо `PUMP`);
- пометки акций и других TradFi-активов (`AMDSTOCK`);
- тот же тикер для другого актива (`CAT` на Binance — акция Caterpillar).

Найденное опишите в `CoinAliases` или `StockSuffix` биржи в `ExchangeCatalog` и добавьте случаи в тест `ExchangeCatalog_ResolvesCommonCoin`. Правила сопоставления описаны в [Arbitrage](arbitrage.md).

## Текущие ставки

Шлюз выбирает `ExchangeMarketDataModule`. Запросы трёх бирж, проверка котировок и формирование снимка находятся в `GetCurrentRates`.

```mermaid
sequenceDiagram
    participant Caller as CurrentMarketData
    participant M as ExchangeMarketDataModule
    participant G as Выбранный IExchangeGateway
    participant SDK as API биржи
    participant N as ExchangeCatalog
    Caller->>M: GetCurrentRatesAsync(exchange)
    M->>G: GetCurrentRatesAsync
    G->>SDK: Запросить market data
    SDK-->>G: Funding, цены и время выплаты
    G->>N: Проверить и нормализовать символы
    N-->>G: Symbol (например BTC-USDT)
    G-->>M: Result<CurrentRates>
    M-->>Caller: Result<CurrentRates>
```

Binance параллельно получает mark prices, интервалы funding, bid/ask и объёмы за 24 ч (через `BinanceMarketDataCache`). Метод `GetBookQuotesAsync` загружает bid/ask одним пакетным запросом book ticker. При сбое загрузки интервалов шлюз записывает предупреждение `GetFundingIntervals` и берёт последние успешно полученные интервалы из `BinanceMarketDataCache`, если им не больше часа: интервалы меняются редко, а без них из цикла выпали бы все пары. Если сохранённых интервалов нет или они старше часа, пары без корректного интервала исключаются. Bybit получает ставки, интервалы и bid/ask одним запросом linear tickers. OKX параллельно получает список swap-инструментов, mark prices, funding rates и bid/ask из swap tickers. Индексную цену модуль не собирает: её никто не читал, а отдельный обязательный запрос OKX при сбое исключал биржу из цикла (поле удалено 2026-12-07).

Шлюз OKX строит множество допустимых swap-символов и фильтрует по нему ставки без учёта регистра. `GetTickersAsync` берёт bid/ask и объём из одного пакетного запроса swap-тикеров.

Снимок также содержит ликвидность ноги в USD: `Volume24hUsd` и `OpenInterestUsd`.

| Биржа | Объём за 24 ч | Открытый интерес |
|---|---|---|
| Bybit | `turnover24h` из тех же linear tickers | `singleOpenInterestValue` оттуда же — одна сторона, как на сайте Bybit и у других бирж (`openInterestValue` считает лонги и шорты вместе и вдвое больше). Если `singleOpenInterestValue` нет, берётся `openInterestValue / 2` |
| OKX | `volCcy24h` swap-тикеров (в монетах; в SDK это `QuoteVolume`) × последняя цена | один пакетный запрос `public/open-interest`, поле `oiUsd` |
| Binance | `quoteVolume` одного пакетного запроса `ticker/24hr` (вес 40), кэшируется в `BinanceMarketDataCache` на минуту | `openInterest` отдаётся только по одному символу, поэтому его читает фоновый `BinanceMarketDataCache` (singleton): за цикл 20 давно не обновлявшихся символов, 4 запроса параллельно, вес 1. Значение в монетах умножается на mark price. После старта API полный обход (776 символов на 26.12) занимает около 2 минут, до этого OI у Binance пустой. Символ, запрос по которому не удался, сохраняет прошлое значение и уходит в конец очереди, а в журнал пишется одно предупреждение на пакет |

Лимиты ставки за выплату (`FundingRateCap`, `FundingRateFloor`, доли) берутся из уже выполняемых запросов: Binance — `adjustedFundingRateCap/Floor` из `fundingInfo`, Bybit — `fundingCap` из linear tickers (одно значение на обе стороны, нижний лимит = −cap), OKX — `maxFundingRate`/`minFundingRate` из `funding-rate`. Лишнего веса запросов нет.

Bybit около минуты после выплаты отдаёт в `fundingRate` только процентную составляющую (0,01% за 8 ч, у часового контракта 0,00125%): премии за новый интервал ещё нет ([подробности](../../exchanges/bybit.md#текущие-данные)). В это время у всех пар с часовой ногой Bybit была неверная ставка, а пары, у которых вторая нога тоже на базовой ставке, пропадали как «ставки равны». `BybitForecastHold` (singleton) помнит последний прогноз каждого символа и в течение двух минут после выплаты заменяет ставку, равную ровно процентной составляющей, прошлым прогнозом. Такой снимок помечен `FundingRateHeld`, а таблица пишет об этом в подсказке ставки.

При сбое необязательного запроса котировок, объёма или открытого интереса снимок возвращается без этих полей.

### Состояние инструментов и делистинг

Инструмент, который сейчас не торгуется, в снимок не попадает: его цена заморожена и даёт ложный спред (EWY 15.12: OKX перевёл контракт в `rebase`, дашборд показывал спред цены 15%). У инструмента с объявленным делистингом снимок содержит `DelistingOnUtc` — время расчёта. До него биржа обычно принимает только ордера на закрытие, а цена и ставка уходят от других бирж (LYN 15.12 выглядел лучшей парой с APR 1 399%).

| Биржа | Откуда | Торгуется | Делистинг |
|---|---|---|---|
| Binance | `GET /fapi/v1/exchangeInfo` (вес 1, около 1 МБ) | `status = TRADING`; `SETTLING` и `PENDING_TRADING` отбрасываются | `deliveryDate` раньше 2099 года. У бессрочных без объявления — 4133404800000 (2100 год). В период «только закрытие» `status` остаётся `TRADING`, поэтому делистинг виден только по дате |
| Bybit | `GET /v5/market/instruments-info?category=linear` (до 1000 на страницу, по `nextPageCursor`) и второй проход со `status=PreLaunch`: без статуса Bybit отдаёт только `Trading`, а pre-market контракты (OPENAI, MOONSHOT, OURA — `stock`, `PreLaunch`) без них остались бы без типа | всё, кроме `PendingOpen`, `Settling`, `Delivering`, `Closed`. Проверено 18.12: в тикерах Bybit только символы `Trading` и `PreLaunch`, остановленные туда не попадают | `deliveryTime` не `0`. Проверено 18.12: AEON, AIOZ, RESOLV, SOPH, SOSO — `Trading` и `deliveryTime` 19.12 09:00 UTC |
| OKX | тот же `GET /api/v5/public/instruments?instType=SWAP`, что и список swap-символов | `state = live`; `rebase`, `suspend`, `preopen` отбрасываются | `expTime` не пустой (у SWAP при делистинге ещё не наблюдался) |

Из тех же списков берётся тип актива (`AssetType` в SharedKernel): что отслеживает контракт.

| Биржа | Поле | Акции | Сырьё | Прочее | Крипта |
|---|---|---|---|---|---|
| Binance | `underlyingType` | `EQUITY`, `HK_`/`KR_`/`CN_`/`TW_EQUITY` | `COMMODITY` | `FX`, `PREMARKET` (pre-IPO) | `COIN`, `INDEX` (BTCDOM, ALL) |
| Bybit | `symbolType` | `stock`, `ETF`, `xStocks` | `commodity` | `forex` | пусто, `innovation`, `adventure` |
| OKX | `instCategory` | 3 | 4 | 5, 6; а также `ruleType = pre_market` (OPENAI, MOONSHOT, OURA лежат в категории 3) | 1 |

В enum SDK Binance нет `TW_EQUITY` (TSMC, MEDIATEK, FOXCONN, ASE): SDK читает его как `Coin`. Поэтому `Coin` с пометкой `TradFi` в `underlyingSubType` считается акцией, самым частым видом TradFi. Без списка инструментов и для символа, которого в нём нет, тип — крипта.

Списки Binance и Bybit читает `InstrumentCatalogCache` (singleton) не чаще раза в минуту (`RefreshInterval`): у Binance это около 1 МБ JSON (55 КБ в сжатом виде), у Bybit — около 100 КБ в сжатом. Если запрос не удался, он повторяется в следующем цикле, а пока используется последний список, пока ему не больше часа (`MaxAge`). Без списка, а также для символа, которого в нём ещё нет (новый листинг), инструмент считается торгуемым и без делистинга: сбой этого запроса ничего не скрывает. OKX читает список инструментов каждый цикл, как и раньше. Вместе с котировками шлюз возвращает торгуемые символы из списка (`CurrentRates.TradingSymbols`, `null` — список неизвестен), и `CurrentMarketData` сразу убирает котировки остальных. Поэтому остановленный контракт пропадает из таблицы не позже чем через минуту, у OKX — в следующем цикле (до 2026-12-26 — до 10 минут). Bybit остановленный контракт не отдаёт ни в тикерах, ни в списке, поэтому признак — отсутствие среди торгуемых, а не статус. Если список не читается, действует последний, и остановка видна только после удачного чтения.

### Лимит запросов Binance

USD-M Futures ограничивает вес запросов 2400 в минуту на IP. При сборе каждые 3 секунды на цикл уходит: premiumIndex 10, bookTicker 5, fundingInfo 1, открытый интерес 20; объём (40) — раз в минуту. Итого около 760 в минуту, около 32% лимита; замер по заголовку `x-mbx-used-weight-1m` 2026-12-21 показал 634. Без кэша объёма и с пакетом 40 было около 1050. История ставок (`fundingRate`) считается по отдельному лимиту 500 запросов за 5 минут, общему с `fundingInfo` (до 100 из них). Клиент SDK работает с `RateLimiterEnabled`, поэтому при приближении к лимиту он задерживает запросы, а не получает 429. В `CurrentRateSnapshot` обе цены заполняются, только если они положительны и bid не превышает ask. Цена маркировки, которой биржа не прислала, — `null`, а не 0: интерфейс тогда берёт середину стакана. За запись и актуальность снимков отвечает модуль `CurrentMarketData`.

## Исторические ставки

Шлюз выбирает `ExchangeMarketDataModule`. Шлюз читает всё окно `[From, To]` и преобразует ответ в `HistoricalRatePoint`.

```mermaid
sequenceDiagram
    participant Caller as HistoricalRates
    participant M as ExchangeMarketDataModule
    participant G as Выбранный IExchangeGateway
    participant N as ExchangeCatalog
    participant SDK as SDK биржи
    Caller->>M: GetHistoricalRatesAsync(exchange, symbol, from, to)
    M->>G: GetHistoricalRatesAsync(request)
    G->>N: FormatSymbol(exchange, symbol)
    N-->>G: Формат символа API биржи
    loop Пока страница полная и не дошли до From
        G->>SDK: Funding history до конца страницы
        SDK-->>G: Точки выплаты, новые первыми
    end
    G-->>M: Result<HistoricalRatePoint[]>
    M-->>Caller: Result<HistoricalRatePoint[]>
```

`HistoricalRatesRequest` содержит биржу, символ и диапазон времени. Размер страницы шлюз берёт максимальный для своей биржи, а биржи ограничивают его по-разному:

- Bybit отдаёт не больше 200 записей, OKX — не больше 100, обе начиная с самых новых. `BaseExchangeGateway.ReadNewestFirstPagesAsync` читает окно постранично назад: следующая страница заканчивается на 1 мс раньше самой старой записи предыдущей. Чтение останавливается на неполной странице, на `From` или после 50 страниц (с предупреждением в логе). 31 день часовых выплат — до 4 запросов к Bybit и до 8 к OKX; пары с выплатой раз в 8 часов укладываются в один запрос.
- Binance отдаёт до 1000 записей, начиная со старых. Сборщик читает 31 день — не больше 744 часовых выплат и редких специальных выплат фондовых контрактов, поэтому хватает одного запроса. Окно длиннее 41 дня для часовых пар потребовало бы постраничного чтения вперёд. Разовую ставку (`rateType: Special`, у обычных — `Regular`) шлюз отмечает в `HistoricalRatePoint.IsSpecial`; у Bybit и OKX признак всегда `false`.
- Bybit вызывается через V5 API напрямую (`/v5/market/funding/history`): общий клиент `CryptoExchange.Net` отбрасывает запись на границе диапазона, из-за чего полная страница выглядела бы неполной.

Binance и OKX используют прямые методы SDK с обеими границами. В Shared API закреплённых версий Binance опускает `endTime`, а OKX — `before`. Прямые вызовы сохраняют точки из ответа биржи. Лимит OKX составляет 100 точек на запрос.

**Выплаты всех контрактов.** `IExchangeBulkHistoryModule.GetAllHistoricalRatesAsync(exchange, from, to)` возвращает выплаты всех USDT-контрактов биржи за короткий период. Такой запрос есть только у Binance (`fundingRate` без `symbol`, до 1000 записей на страницу), для Bybit и OKX метод возвращает `null`. Следующая страница начинается со времени последней записи предыдущей, повторы отбрасываются. Неполный ответ — это ошибка, иначе отсутствующие выплаты выглядели бы неопубликованными. Проверено 26.12 на выплатах 24.12 16:00 UTC: все 776 строк базы совпали с ответом; лишние 7 — остановленные контракты (EOS, MATIC и другие), их отбрасывает `HistoricalRates`.

Модуль приводит время выплат к UTC и добавляет время наблюдения. Сохранение, повторы и паузы сбора принадлежат `HistoricalRates`.

## Стакан заявок

`IExchangeOrderBookModule.GetOrderBookAsync(exchange, symbol)` читает стакан одного символа с биржи в момент вызова: фонового опроса нет. Символ — как биржа его листит, в нормализованном виде (`1000PEPE-USDT` у Binance). Глубина на сторону: Binance `GET /fapi/v1/depth` — 500 уровней, Bybit `GET /v5/market/orderbook` (`linear`) — 1000, OKX `GET /api/v5/market/books` — 400. Если уровней меньше, биржа отдаёт сколько есть. Bybit и OKX берут одинаковую плату при любой глубине, поэтому у них — максимум метода (OKX на больше 400 отвечает ошибкой; до 5000 даёт только `books-full` со строгим лимитом). Binance принимает только 5, 10, 20, 50, 100, 500, 1000, и вес растёт с глубиной: 500 уровней — 10, 1000 — 20 из 2400 в минуту на IP, общих со сбором ставок (он тратит около 760). Страница пары спрашивает раз в 2 секунды, то есть 300 в минуту при 500 уровнях против 600 при 1000. 50 уровней не хватало: у FIGHT на Bybit это около $4 тыс., меньше обычной ноги.

`OrderBookSnapshot` отдаёт bids от лучшей цены вниз и asks от лучшей вверх; уровни с нулевой ценой или количеством отбрасываются. Количество — в единицах символа биржи, как и цены в котировках. OKX указывает количество в контрактах (у `BTC-USDT-SWAP` контракт — 0,01 BTC), поэтому шлюз умножает его на размер контракта `ctVal` из `GET /api/v5/public/instruments`; размер обновляется при каждом чтении списка инструментов (раз в цикл сбора), потому что перерасчёт (`rebase`) может его изменить. Отдельный запрос нужен, только если список ещё не прочитан.

Модуль вызывает `CurrentMarketData` из среза `GetOrderBook` для терминалов на страницах пары и позиции.

## Ошибки и гарантии

`BaseExchangeGateway` переводит большинство сбоев в `Result.Failure` с кодами `Exchange.Timeout`, `Exchange.RateLimited`, `Exchange.GeoRestricted`, `Exchange.Authentication`, `Exchange.InvalidRequest`, `Exchange.AccessDenied`, `Exchange.InvalidResponse`, `Exchange.Network` или `Exchange.UpstreamUnavailable`. Код и причину определяет `ExchangeFailure`. Он использует типы ошибок SDK для лимитов, десериализации и неверных параметров: на неизвестный символ Bybit и OKX отвечают HTTP 200, и только тип SDK показывает, что это `Exchange.InvalidRequest`. HTTP-статус и текст ответа помогают различить неоднозначные сбои, например геоблокировку и обычный `403`.

Запрошенная вызывающей стороной отмена (`CancellationToken`), например при остановке приложения, пробрасывается как `OperationCanceledException`. SDK сообщает об оборванном запросе неудачным результатом, а не исключением, поэтому любой сбой при уже отменённом токене тоже считается отменой: он не логируется как ошибка биржи. Ошибки запросов шлюз пишет в журнал как Warning, длительность успешных — на Debug. В SDK включён собственный rate limiter. Решение о повторе исторической задачи принимает `HistoricalRates`.

Для текущих и исторических ставок и стакана выбирается только gateway запрошенной биржи.

## Основные файлы и проверки

- [Публичный контракт](../../../src/Modules/ExchangeIntegration/FundingMonitor.ExchangeIntegration.Contracts/IExchangeMarketDataModule.cs)
- [Регистрация модуля](../../../src/Modules/ExchangeIntegration/ExchangeIntegrationModule.cs)
- [Маршрутизация текущих и исторических ставок](../../../src/Modules/ExchangeIntegration/ExchangeMarketDataModule.cs)
- Запросы текущих ставок по биржам — [Binance](../../../src/Modules/ExchangeIntegration/GetCurrentRates/Gateways/BinanceExchangeGateway.CurrentRates.cs), [Bybit](../../../src/Modules/ExchangeIntegration/GetCurrentRates/Gateways/BybitExchangeGateway.CurrentRates.cs), [OKX](../../../src/Modules/ExchangeIntegration/GetCurrentRates/Gateways/OkxExchangeGateway.CurrentRates.cs).
- Запросы истории по биржам — [Binance](../../../src/Modules/ExchangeIntegration/GetHistoricalRates/Gateways/BinanceExchangeGateway.HistoricalRates.cs), [Bybit](../../../src/Modules/ExchangeIntegration/GetHistoricalRates/Gateways/BybitExchangeGateway.HistoricalRates.cs), [OKX](../../../src/Modules/ExchangeIntegration/GetHistoricalRates/Gateways/OkxExchangeGateway.HistoricalRates.cs).
- Запросы стакана по биржам — [Binance](../../../src/Modules/ExchangeIntegration/GetOrderBook/Gateways/BinanceExchangeGateway.OrderBook.cs), [Bybit](../../../src/Modules/ExchangeIntegration/GetOrderBook/Gateways/BybitExchangeGateway.OrderBook.cs), [OKX](../../../src/Modules/ExchangeIntegration/GetOrderBook/Gateways/OkxExchangeGateway.OrderBook.cs) (перевод контрактов в монеты).
- [Общая часть шлюзов](../../../src/Modules/ExchangeIntegration/Gateways/BaseExchangeGateway.cs) и [классификация ошибок](../../../src/Modules/ExchangeIntegration/Gateways/ExchangeFailure.cs)
- [Каталог бирж, форматы символов и торговые ссылки](../../../src/FundingMonitor.SharedKernel/ExchangeCatalog.cs)
- [Unit tests](../../../tests/FundingMonitor.ExchangeIntegration.UnitTests/ExchangeMarketDataModuleTests.cs) и [gateway integration tests](../../../tests/FundingMonitor.ExchangeIntegration.IntegrationTests/Gateways)

Особенности API каждой биржи, проверенные на живых данных, собраны в [Особенностях бирж](../../exchanges/index.md).

Потоки с участием других модулей показаны в [сквозных сценариях](../scenarios.md).
