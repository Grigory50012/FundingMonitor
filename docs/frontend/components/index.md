# Frontend Components

Документация по текущей frontend-структуре `frontend/FundingMonitor.Web`.

## Текущая структура

Общая типографика панелей задаётся в `frontend/FundingMonitor.Web/src/index.css`: переменные `--panel-title-size` (16 px), `--panel-text-size` (12 px), `--panel-caption-size` (10 px). Классы `panel-title`, `panel-text`, `panel-value` и `panel-caption` применяются к заголовкам, основному тексту, числовым значениям и вторичным подписям. `Panel` задаёт общий основной размер через `dashboard-panel`; `dashboard-control` использует тот же размер текста; поля, фильтры и кнопки — без рамки на мягкой подложке высотой 28 px. Переключатели строятся только через `SegmentedControl` (классы `segmented`, `segmented-item`); выбор одного значения из списка, когда сегменты заняли бы слишком много места в строке, — через `SelectMenu` (кнопка `dashboard-control` с меню `popover`); кнопки-иконки — классом `icon-button`. Для изменения масштаба редактируйте эти переменные, а не отдельные компоненты.

| Слой | Путь | Назначение |
| --- | --- | --- |
| App | `src/app` | `providers` — подключение TanStack Query; `ErrorBoundary` — сообщение вместо пустой страницы, если отрисовка упала |
| Widgets | `src/widgets/dashboard` | Dashboard page, orchestration hook и переключатель «Найти арбитраж / Мои позиции» (`MainSwitch`) |
| Widgets | `src/widgets/pair-analysis` | Страница анализа пары; общая с позицией история пары (`usePairHistory`, `PairHistorySection`) |
| Widgets | `src/widgets/positions` | «Мои позиции» и страница позиции |
| Features | `src/features/historical-rates` | History API, график и таблица APR |
| Features | `src/features/arbitrage` | Таблица арбитража, вкладка «Фьючерсы», общие контролы фильтров, список монет для полей выбора (`useCoins`), легенда таблицы (`ArbitrageLegend`) |
| Features | `src/features/positions` | Позиции: список, форма, терминал выхода, расчёт P&L |
| Features | `src/features/terminal` | Терминал входа, общая рамка обоих терминалов (`TerminalLayout`), стаканы (`useOrderBooks`), расчёты `terminalModel.ts` |
| Features | `src/features/refresh` | Общая частота автообновления (`useRefreshInterval`) |
| Features | `src/features/filters` | Фильтры вкладок арбитража: `CompactFilter` (монета и биржи), `FilterBar` (со списком типа актива), `usePersistedFilters`, `NumericFilter`, `ResetButton` |
| Entities | `src/entities/exchange` | Exchange constants и `ExchangeLink` (бейдж биржи со ссылкой на пару) |
| Entities | `src/entities/coin` | `coinOf` — монета символа (`BTC-USDT` → `BTC`); `CoinIcon` — иконка монеты с кругом-заглушкой, адрес и состояние иконок в `coinIconModel.ts` |
| Shared UI | `src/shared/ui` | `Panel`, `SegmentedControl`, `SelectMenu` (выпадающий выбор одного значения), `PriceValue` (полная запись числа в подсказке), `CopyText` (копирование по клику), `AnchoredTooltip` с хуком `useAnchoredTooltip`, `Spinner`, `ErrorBanner` (ошибка страницы над панелями) |
| Shared API | `src/shared/api` | Axios client и текст ошибки (`getApiErrorMessage`): при отказе запроса (4xx) — пояснение сервера, при сбое сервера (5xx) или связи — русский текст страницы |
| Shared lib/hooks | `src/shared/lib`, `src/shared/hooks` | Форматирование, суммы и цвет P&L (`money.ts`), цвет роли (`roleColor`), разбор ввода (`parsePercent`, `parseUsdAmount`), `sessionStore` (sessionStorage без ошибок при отключённом хранилище), `useLocalStorage`, `useNow` (текущее время с заданным шагом для отсчётов) |

## Активные UI части

Четыре страницы на React Router ([ADR 0017](../../adr/0017-frontend-pages-and-routing.md), [ADR 0018](../../adr/0018-manual-positions-module.md)), маршруты в `src/App.tsx`:

- **Главная** `/` (`src/widgets/dashboard/DashboardPage.tsx`) — в шапке переключатель «Найти арбитраж / Мои позиции» (`MainSwitch`); панель «Арбитраж» на всю высоту экрана с вкладками «Фандинг» ([ArbitrageTable](ArbitrageTable.md)) и «Фьючерсы» ([FuturesPanel](FuturesPanel.md)), у каждой своя строка фильтров. Вкладка — в адресе (`/?tab=futures`), поэтому «назад» возвращает на неё. Клик по строке открывает анализ пары.
- **Анализ пары** `/pair/:symbol/:exchangeA/:exchangeB` (`src/widgets/pair-analysis/PairPage.tsx`), например `/pair/FIGHT-USDT/Binance/Bybit`, с `?tab=futures` — если пару открыли из фьючерсов. Две панели на высоту экрана, плотно, как в терминалах бирж: отступ страницы и промежуток между панелями 6 px (`p-1.5`, `mt-1.5`), внутри панелей 8–12 px, скругление `rounded-lg` (общее для `Panel`). Так же плотно устроена главная: `p-1.5`, панель арбитража `p-3`. Верхняя — живая ситуация, низкая панель (`px-3 py-2`): та же строка пары, что в таблице (`ArbitrageTable` с `standalone`, без колонки «APR 3д»); кнопка «← Арбитраж» стоит в заголовке колонки «Символ» (`symbolHeader`), а если строки нет — над сообщением. Нижняя — история пары: над графиком переключатели вида и периода, график ([HistoryPanel](HistoryPanel.md)) и таблица APR ([HistoryTable](HistoryTable.md)); переключатели отделены от строки пары, потому что её не меняют. Монета, ноги и интервалы видны в строке, поэтому отдельного заголовка истории нет. Справа от панели истории — сворачиваемый терминал входа ([TerminalPanel](TerminalPanel.md)) на вкладке «Фандинг».

- **Мои позиции** `/positions` и **позиция** `/positions/:id` — [Positions](Positions.md): открытые позиции в их направлении с P&L по цене; страница позиции устроена как анализ пары, но сверху — строка позиции из списка, а справа вместо терминала входа — терминал выхода.

Адрес задаёт монету и две биржи; направление Short/Long не входит в адрес, его берёт живая строка. Разбор и сборка адреса — `pairRoute.ts` (`parsePairParams`, `pairPath`; тест `tests/widgets/pair-analysis/pairRoute.test.mjs`).

Файлы страницы пары в `src/widgets/pair-analysis`:

| Файл | Что делает |
| --- | --- |
| `PairPage.tsx` | Раскладка: панель пары, панель истории, терминал входа |
| `usePairAnalysis.ts` | Данные страницы: пара из адреса, живая строка (обновление с общей частотой автообновления), «назад»; история — через `usePairHistory` |
| `usePairHistory.ts` | История пары для графика и таблицы APR, сохранённые вид и период графика; общая со страницей позиции |
| `PairHistorySection.tsx` | Панель истории: переключатели, график, таблица APR |
| `pairAnalysisModel.ts` | Расчёты (тест `tests/widgets/pair-analysis/pairAnalysisModel.test.mjs`): направление и символы бирж из живой строки или из состояния перехода, ноги истории со ссылками, текущим интервалом и его сменами (смена засчитывается, когда её подтверждают два интервала подряд, вторым считается промежуток до следующей выплаты, о которой сообщает биржа; смена, о которой биржа сообщила заранее, — `announced`, от подтверждённого интервала `confirmedInterval`; отметка стоит там, где начинается новое расписание: на последней выплате по старому интервалу или на переходной выплате), живые ставки для графика, средний спред и итог за период |
| `HistoryToolbar.tsx` | Переключатели над графиком: вид, «ср. за …» / «итого за …», тумблер «С входа» на странице позиции, период |
| `HistoryLegs.tsx` | `HistoryLegs` — ноги со ссылками и интервалами, когда живой строки нет; смены интервала отмечены на графике (`intervalMarks`) |
| `pairAnalysisFormat.ts` | Текст смен интервала: «5 дек 08:00: 8ч → 4ч» |

| Документ | Реальная реализация | Назначение |
| --- | --- | --- |
| [HistoryTable](HistoryTable.md) | `src/features/historical-rates/HistoryAprSummary.tsx` | APR по периодам (считается на frontend) |
| [HistoryPanel](HistoryPanel.md) | `src/features/historical-rates/HistoryChartPanel.tsx` и модули графика (`historyChartData.ts`, `historyChartModel.ts`, `historyChartHover.tsx`) | График исторических rates |
| [ArbitrageTable](ArbitrageTable.md) | `src/features/arbitrage/ArbitrageTable.tsx`, части — в `src/features/arbitrage/table` | Таблица арбитража (фандинг и фьючерсы) |
| [FuturesPanel](FuturesPanel.md) | `src/features/arbitrage/FuturesPanel.tsx`, `RefreshControl.tsx`, `src/features/filters` | Вкладка «Фьючерсы»; общие для обеих вкладок `FilterBar`, `usePersistedFilters`, `NumericFilter`, `ResetButton`, `RefreshControl` |
| [TerminalPanel](TerminalPanel.md) | `src/features/terminal/TerminalPanel.tsx`, `terminalModel.ts` | Терминал входа на странице пары: калькулятор входа |
| [Positions](Positions.md) | `src/widgets/positions`, `src/features/positions` | «Мои позиции», страница позиции, терминал выхода, форма позиции |
| [CompactFilter](CompactFilter.md) | `src/features/filters/CompactFilter.tsx` | Поиск монеты и мультивыбор бирж в фильтрах арбитража |

## Удалённые legacy-компоненты

`CoinSelector` и `ExchangeSelector` удалены; их функции объединены в `CompactFilter`. Неиспользуемые `ExchangeBadge`, `EmptyState`, общий `SortIcon`, `shared/lib/sort.ts` и `shared/lib/symbols.ts` удалены. Таблица текущих ставок `CurrentRatesTable` удалена (коммит `d6e81cd`). Legacy `src/components`, `src/containers`, root `src/api` и feature-agnostic data hooks также удалены: widgets импортируют feature owners напрямую.

## Data Flow

```text
DashboardPage -> useDashboardData -> useArbitrageRates / useCoins (список монет)
              -> FuturesPanel -> useFuturesArbitrage
PairPage      -> usePairAnalysis -> useArbitrageRates (все пары монеты) / useFuturesArbitrage (вкладка «Фьючерсы») / usePairHistory -> useHistoryRates
PositionsPage -> useOpenPositions / usePositionRows (строка пары в направлении позиции) / usePositionMutations
PositionPage  -> usePosition / usePositionRows / usePairHistory -> useHistoryRates
Терминалы     -> useOrderBooks (/OrderBook, страницы пары и позиции)
-> feature-owned endpoint functions
-> /api/v1/*
```

`useFuturesArbitrage` загружает `/Arbitrage/futures` и обновляется своим `refetchInterval`. Частоту автообновления (3/5/10/30 с, по умолчанию 5) пользователь выбирает в `RefreshControl`; она общая для всех страниц (`useRefreshInterval`). На главной таймер `useDashboardData` с этой частотой обновляет арбитраж фандинга; при остановленном автообновлении таймер ничего не запускает. На странице пары свой таймер (`startDashboardRefresh`) с той же частотой обновляет строки монеты без фильтров главной — из них панель пары и живые ставки графика. Кэш TanStack Query общий, поэтому при возврате на главную таблица показывается сразу. APR истории по периодам рассчитывается на frontend (`aprStats.ts`) из данных `useHistoryRates`. API-функции каждого feature используют общий Axios client и generated DTO types; composition features задумана только в `widgets` и `app`. Исключения: `arbitrage` берёт фильтры из `filters` (`FuturesPanel.tsx`) и частоту из `refresh`; `positions` — общие части `arbitrage`, `refresh` и `terminal` (стаканы, расчёт исполнения); `terminal` — только тип `PositionDraft` из `positions`. ESLint запрещает импорты лишь между `historical-rates` и `arbitrage`, остальное держится на договорённости.

Backend состоит из модулей `CurrentMarketData`, `HistoricalRates`, `Arbitrage`, `Positions`, `CoinIcons` и `ExchangeIntegration`, зарегистрированных в `FundingMonitor.ApiHost`. HTTP-маршруты и OpenAPI-контракт сохранены. APR текущих ставок, spread и freshness рассчитываются на backend, исторический APR по периодам — на frontend; frontend отвечает за отображение, фильтры, сортировку и состояние UI. Типы обновляются через `npm run generate:api-types` из единого `/openapi/v1.json`.

## State

- Все ключи `localStorage` и `sessionStorage` объявлены в `src/config/storageKeys.ts` (`STORAGE_KEYS`). Значения ключей — то, что уже сохранено у пользователей: переименование сбрасывает настройку.
- Фильтры сохраняются через `useLocalStorage` и восстанавливаются после перезагрузки страницы.
- Фильтры фандинга и фильтры фьючерсов (`arbitrage.futures.filters`) хранятся отдельно. Выбранная пара хранится в адресе; прежний ключ `fundingMonitor.mainFilters` (`STORAGE_KEYS.legacyMainFilters`) удаляется при запуске.
- В `sessionStorage` (до закрытия вкладки браузера): прокрутка таблицы каждой вкладки (`fundingMonitor.arbitrageScroll.funding` / `.futures`) и последняя открытая пара (`STORAGE_KEYS.lastPair`), которая подсвечена в таблице при возврате.
- Избранное, чёрный список, частота автообновления и настройки терминалов тоже сохраняются в `localStorage`.
- Вид графика истории (`historyViewMode`: `spread` | `cumulative` | `exchanges`) и период графика сохраняются в `localStorage`.
- Сортировка, размер и номер страницы арбитража сохраняются после перезагрузки, отдельно для фандинга и фьючерсов. При изменении фильтров, сортировки или размера страницы арбитраж возвращается на первую страницу; при уменьшении результатов выбирается последняя доступная страница после загрузки данных.
- TanStack Query управляет серверными данными; Redux и Zustand сейчас не используются.

## Связанные заметки

- [Архитектура](../../architecture/index.md)
- [Описание проекта](../../project/overview.md)
