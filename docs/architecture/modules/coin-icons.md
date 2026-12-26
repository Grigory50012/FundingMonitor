# CoinIcons

Модуль отдаёт иконки монет для таблиц. `ApiHost` подключает проект `FundingMonitor.CoinIcons` через `AddCoinIconsModule`. На другие модули он не ссылается и базы не использует: иконку монеты фронтенд запрашивает сам, передавая тип актива пары.

## Источник

Иконки берутся с CoinMarketCap, из открытых адресов, которыми пользуется сам сайт; API-ключ не нужен (проверено 2026-12-24):

- карта активов «тикер → id» — `GET https://api.coinmarketcap.com/data-api/v3/map/all?listing_status=active&start=1&limit=9999`, поле `data.cryptoCurrencyMap` (`id`, `symbol`, `name`, `rank`). Один запрос отдаёт все 7650 активных активов; `limit` больше 9999 — ошибка 400. Неотслеживаемые (`listing_status=untracked`, на сайте «Price not tracked») — ещё около 30 000 записей на четырёх страницах; среди них контракты на акции, которых нет в активных (Cognex, Roblox). Если они не загрузились, карта используется без них;
- иконка — `https://s2.coinmarketcap.com/static/img/coins/64x64/{id}.png`, PNG 64×64. У несуществующей — 403.

Иконки бирж (CDN OKX и Binance) и логотипы TradingView рассматривались. CoinMarketCap один покрывает почти всё: 212 из 213 крипто-монет таблицы и 82 из 90 TradFi-пар по тикеру; с правилами для TradFi, ручными соответствиями и иконками из модуля — все 521 монета обеих вкладок против 182 и 42 у OKX вместе с Binance. CoinGecko отклонён: нужен ключ с лимитами, а акций нет.

## Выбор актива

Один тикер часто означает несколько активов (ARC, BAN, BTR), а бессрочные контракты на акции и сырьё CoinMarketCap ведёт отдельными записями «(Derivatives)» рядом с монетами того же тикера (CVX: Convex Finance и Chevron). `CoinIconResolver`:

- крипта — отслеживаемая запись с лучшим рейтингом, кроме контрактов и токенизированных акций. Неотслеживаемые записи для крипты не берутся: под живым тикером там часто мёртвый однофамилец (CROSS — CrossPad); для `1000PEPE`, `1MBABYDOGE` при отсутствии точного тикера — монета без множителя;
- TradFi (`stock`, `commodity`, `other`) — запись о бессрочном контракте, в том числе неотслеживаемая (CGNX, RBLX): CMC подписывает её и «(Derivatives)», и «(Derivative)» (PFE, MELI, EWZS). Если её нет — токенизированная акция под тикером `T`, `TX` (xStock), `TON` (Ondo) или `TB` (bStocks): MPWR → `MPWRX`, SPCH → `SPCHX`. Токены Robinhood не берутся: у них логотип Robinhood, а не компании. Токены Coinbase (`…c`) тоже: у единственного нужного (FLYc, Firefly Aerospace) в CMC картинка Fly Leasing. Обычная монета акции не достаётся никогда: по рейтингу XAU — мем-коин «XAU9999 Meme», а не золото, MPWR — монета Empower.

Ручные соответствия «монета → id CoinMarketCap» — в `CoinIconResolver`:

- `TradFiOverrides` — акции, которые CoinMarketCap ведёт под другим тикером. Корейские акции он записывает кодом биржи KRX, а биржи фьючерсов — названием компании: SAMSUNG → `005930` (Samsung Electronics), SKHYNIX → `000660` (SK hynix), HYUNDAI → `005380` (Hyundai Motor); гонконгские — кодом HKEX: LENOVO → `HK0992`. Проверено 2026-12-24.
- `CryptoOverrides` — монеты под другим тикером или такие, у которых лучшая по рейтингу запись — чужой актив. PHAROS → `PROS` (Pharos; тот же тикер у Prosper и Prospective); CROSS → `ONE` (ONEchain: цена совпадает с CROSS на биржах, $0,093; под тикером CROSS в CMC — мёртвая CrossPad). Близкие по рейтингу тикеры (BTR, MASK, MEME, RATS) выбираются верно без исправлений. Проверено 2026-12-24.
- Иконки из модуля (`BundledIcons/*.png`, копируются в выходной каталог) — для акций, которые CoinMarketCap рисует неверно или не рисует: FLY (в карте только токен Coinbase с картинкой Fly Leasing), STXX (у фонда заглушка вместо логотипа), USDEX (записи нет). Взяты с Bybit 2026-12-25, отдаются раньше CMC и только для TradFi. Новую добавьте PNG 64×64 с тикером в имени и тикером в `CoinIconStore.BundledIcons`.

Монета или акция без иконки может быть у CoinMarketCap под другим тикером: найдите её поиском на coinmarketcap.com и добавьте соответствие. На 2026-12-24 проверены все 521 монета обеих вкладок; иконки есть у всех.

## Кеш

`CoinIconStore` (singleton) хранит иконки на диске — `CoinIcons:CacheDirectory`, по умолчанию `<LocalApplicationData>/FundingMonitor/coin-icons` (на macOS `~/Library/Application Support/FundingMonitor/coin-icons`); все иконки таблицы занимают около 2 МБ.

- **Карта** (`CoinMarketCapMap`) хранится в `coinmarketcap-map-v2.json` (версия в имени: карта, сохранённая без неотслеживаемых записей, не используется) и обновляется раз в сутки в фоне. Пока идёт обновление, работает прежняя карта любого возраста: id активов не меняются. До 2026-12-26 запросы ждали обновления, до 5,5 с. Ждать приходится только самую первую загрузку, когда на диске ничего нет. После неудачи повтор — не раньше чем через 5 минут. Если карту не удалось сохранить, она работает до перезапуска.
- **Иконка** `{id}.png` скачивается один раз (одновременные запросы ждут одну загрузку). Через 30 дней она обновляется в фоне, а до этого отдаётся прежний файл. Сбой скачивания повторяется через 5 минут, актив без иконки спрашивается снова через сутки.

## HTTP

| Метод | Путь | Что делает |
| --- | --- | --- |
| GET | `/api/v1/Coins/{coin}/icon?assetType=` | PNG иконки, `Cache-Control: max-age=86400` (сутки: исправленная иконка доходит до таблицы за день); `404` без иконки с `no-store`, чтобы исправление на сервере было видно после обновления страницы. Такой `404` — обычный ответ, поэтому в логе запросов он пишется уровнем Information, а не Warning (`RequestLogging.ExpectedClientErrorItem` из SharedKernel). `assetType` — тип пары (`crypto` по умолчанию, `stock`, `commodity`, `other`). Монета не из 1–30 букв и цифр или неизвестный тип — `400` |

## Где смотреть код

- [HTTP-вход](../../../src/Modules/CoinIcons/CoinIconsController.cs) · [выбор актива](../../../src/Modules/CoinIcons/CoinIconResolver.cs) · [кеш иконок](../../../src/Modules/CoinIcons/CoinIconStore.cs) · [карта активов](../../../src/Modules/CoinIcons/CoinMarketCap/CoinMarketCapMap.cs) · [клиент CoinMarketCap](../../../src/Modules/CoinIcons/CoinMarketCap/CoinMarketCapClient.cs)
- [Тесты модуля](../../../tests/FundingMonitor.CoinIcons.UnitTests) · [тесты эндпоинта](../../../tests/FundingMonitor.ApiHost.IntegrationTests/Endpoints/CoinIcons/GetCoinIconTests.cs)
