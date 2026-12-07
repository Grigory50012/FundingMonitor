# Frontend Components

Документация по текущей frontend-структуре `frontend/FundingMonitor.Web`.

## Текущая структура

Общая типографика панелей задаётся в `frontend/FundingMonitor.Web/src/index.css`: переменные `--panel-title-size` (16 px), `--panel-text-size` (12 px), `--panel-caption-size` (10 px). Классы `panel-title`, `panel-text`, `panel-value` и `panel-caption` применяются к заголовкам, основному тексту, числовым значениям и вторичным подписям. `Panel` задаёт общий основной размер через `dashboard-panel`; `dashboard-control` использует тот же размер текста; поля, фильтры и кнопки — без рамки на мягкой подложке высотой 28 px. Переключатели строятся только через `SegmentedControl` (классы `segmented`, `segmented-item`), кнопки-иконки — классом `icon-button`. Для изменения масштаба редактируйте эти переменные, а не отдельные компоненты.

| Слой | Путь | Назначение |
| --- | --- | --- |
| App | `src/app/providers` | Application-level provider boundary |
| Widgets | `src/widgets/dashboard` | Dashboard page и orchestration hook |
| Features | `src/features/current-rates` | `getCurrentRates` — список монет для фильтров; `currentRatesTableModel.ts` не используется |
| Features | `src/features/historical-rates` | History API, график и таблица APR |
| Features | `src/features/arbitrage` | Таблица арбитража, вкладка «Фьючерсы», общие контролы фильтров |
| Features | `src/features/filters` | Фильтр монеты и бирж для арбитража |
| Entities | `src/entities/exchange` | Exchange constants, `ExchangeBadge` и `ExchangeLink` (бейдж биржи со ссылкой на пару) |
| Shared UI | `src/shared/ui` | `Panel`, `SegmentedControl`, `PriceValue`, `Spinner`, `EmptyState`, `SortIcon` |
| Shared API | `src/shared/api` | Axios client и API error helper |
| Shared lib/hooks | `src/shared/lib`, `src/shared/hooks` | Formatting, sorting, symbols и local storage |

## Активные UI части

`DashboardPage` состоит из двух панелей. Верхняя — секция «История ставок финансирования — {symbol}»: график ([HistoryPanel](HistoryPanel.md)) и под ним таблица APR ([HistoryTable](HistoryTable.md)); в шапке — ноги Short/Long, переключатели вида и периода. Пара выбирается кликом по строке таблицы арбитража, отдельного поиска монеты у истории нет. Нижняя — «Арбитраж» с вкладками «Фандинг» ([ArbitrageTable](ArbitrageTable.md)) и «Фьючерсы» ([FuturesPanel](FuturesPanel.md)), у каждой своя строка фильтров.

| Документ | Реальная реализация | Назначение |
| --- | --- | --- |
| [HistoryTable](HistoryTable.md) | `src/features/historical-rates/HistoryAprSummary.tsx` | APR по периодам (считается на frontend) |
| [HistoryPanel](HistoryPanel.md) | `src/features/historical-rates/HistoryChartPanel.tsx` | График исторических rates |
| [ArbitrageTable](ArbitrageTable.md) | `src/features/arbitrage/ArbitrageTable.tsx` | Таблица арбитража (фандинг и фьючерсы) |
| [FuturesPanel](FuturesPanel.md) | `src/features/arbitrage/FuturesPanel.tsx`, `ArbitrageControls.tsx` | Вкладка «Фьючерсы»; `PercentFilter`, `RefreshControl`, `ResetButton` |
| [CompactFilter](CompactFilter.md) | `src/features/filters/CompactFilter.tsx` | Поиск монеты и мультивыбор бирж в фильтрах арбитража |

## Удалённые legacy-компоненты

`CoinSelector` и `ExchangeSelector` удалены; их функции объединены в `CompactFilter`. Таблица текущих ставок `CurrentRatesTable` удалена (коммит `d6e81cd`). Legacy `src/components`, `src/containers`, root `src/api` и feature-agnostic data hooks также удалены: widgets импортируют feature owners напрямую.

## Data Flow

```text
DashboardPage
-> useDashboardData
-> useHistoryRates / useArbitrageRates / getCurrentRates (один раз, список монет)
-> feature-owned endpoint functions
-> /api/v1/*
```

`FuturesPanel` загружает `/Arbitrage/futures` своим `useQuery`. Общий таймер `useDashboardData` каждые 5 секунд обновляет арбитраж фандинга и строки выбранной в истории монеты (`historyOpportunities`, из них — живые ставки графика); текущие ставки не опрашиваются; при остановленном автообновлении таймер ничего не запускает. APR истории по периодам рассчитывается на frontend (`aprStats.ts`) из данных `useHistoryRates`. API-функции каждого feature используют общий Axios client и generated DTO types; composition features задумана только в `widgets` и `app`. Исключения в `features/arbitrage`: `FuturesPanel.tsx` импортирует `CompactFilter` из `features/filters`, а `FuturesPanel.tsx` и `ArbitrageControls.tsx` — `parsePercent` из `widgets/dashboard/useDashboardData`.

Backend состоит из модулей `CurrentMarketData`, `HistoricalRates`, `Arbitrage` и `ExchangeIntegration`, зарегистрированных в `FundingMonitor.ApiHost`. HTTP-маршруты и OpenAPI-контракт сохранены. APR текущих ставок, spread и freshness рассчитываются на backend, исторический APR по периодам — на frontend; frontend отвечает за отображение, фильтры, сортировку и состояние UI. Типы обновляются через `npm run generate:api-types` из единого `/openapi/v1.json`.

## State

- Фильтры сохраняются через `useLocalStorage` и восстанавливаются после перезагрузки страницы.
- Основной фильтр (выбранная пара истории), фильтры фандинга и фильтры фьючерсов (`arbitrage.futures.filters`) хранятся отдельно.
- Вид графика истории (`historyViewMode`: `spread` | `cumulative` | `exchanges`) и период графика сохраняются в `localStorage`.
- Сортировка, размер и номер страницы арбитража сохраняются после перезагрузки, отдельно для фандинга и фьючерсов. Ключ `STORAGE_KEYS.exchangeSort` объявлен, но не используется. При изменении фильтров, сортировки или размера страницы арбитраж возвращается на первую страницу; при уменьшении результатов выбирается последняя доступная страница после загрузки данных.
- TanStack Query управляет серверными данными; Redux и Zustand сейчас не используются.

## Связанные заметки

- [Архитектура](../../architecture/index.md)
- [Описание проекта](../../project/overview.md)
