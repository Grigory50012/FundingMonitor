# FuturesPanel

Вкладка «Фьючерсы» панели «Арбитраж»: фильтры и таблица фьючерсного арбитража (спред цены между биржами).

## Реальная реализация

```text
frontend/FundingMonitor.Web/src/features/arbitrage/FuturesPanel.tsx
frontend/FundingMonitor.Web/src/features/arbitrage/RefreshControl.tsx
```

## Props

```ts
interface Props {
  availableSymbols: string[];
  /** Auto-refresh on and the cursor not over the table. */
  autoRefresh: boolean;
  onSelect: (row: ArbitrageRow) => void;
  /** Last opened pair; its rows are highlighted. */
  selected?: { symbol: string; short: string; long: string } | null;
  onUpdatedAt: (updatedAt: number) => void;
  onHoverChange: (hovered: boolean) => void;
}
```

## Поведение

- Данные — `GET /api/v1/Arbitrage/futures` (`FuturesArbitrageDto[]`) через собственный `useQuery`, не через общий таймер dashboard. `refetchInterval` — выбранным интервалом автообновления (`useRefreshInterval`, 3/5/10/30 с, по умолчанию 5), пока `autoRefresh` (автообновление включено и курсор не над таблицей); иначе опрос остановлен. Обновления при возврате во вкладку нет.
- Фильтры: монета и биржи (`CompactFilter`), тип актива (`assetType`), «Спред цены от» (`minPriceSpreadPercent`), «Расход APR до» (`maxAdverseAprPercent`), «Объём от» (`minVolume24hUsd`, суммы вида `500K`, `1,5M`), «★ Избранное» (`favoritesOnly`, фильтр на клиенте по общему списку избранного) и «Скрыто N» (общий чёрный список, см. [[ArbitrageTable]]), «Сбросить» — общая строка `FilterBar` с описанием числовых полей `NUMERIC_FILTERS`, состояние — `usePersistedFilters`. Сохраняются в `localStorage` под ключом `arbitrage.futures.filters`, отдельно от фильтров фандинга. При неверном значении запрос не отправляется и вместо таблицы показывается «Введите число от 0»; при ошибке загрузки над таблицей появляется сообщение, а последние загруженные строки остаются (`tableVisibility`); повторы — как у фандинга, два через 2 секунды (`futuresRefreshOptions`).
- Таблица — `ArbitrageTable` с `futures`: 5 колонок «Символ», «Биржи», «Цена в стакане», «Спред цены», «APR фандинга» (цветной: зелёный — в плюс, красный — в минус). Основная пара монеты и сортировка по умолчанию — по `priceSpreadPercent`. Из знаков под символом — только `DEL` (делистинг ноги), без минимальной ширины 1100 px. Сортировка, страница и размер страницы хранятся в отдельных ключах `arbitrage.futures.tableSort`, `arbitrage.futures.page`, `arbitrage.futures.pageSize`.
- Клик по строке вызывает `onSelect`: `DashboardPage` открывает страницу анализа пары с `?tab=futures` — в панели пары строка фьючерсов. Запрос — `useFuturesArbitrage` (`useFuturesArbitrage.ts`), его же использует страница пары с фильтром по монете.
- `onUpdatedAt` передаёт время данных в `RefreshControl` шапки; `onHoverChange` ставит общее автообновление на паузу, пока курсор над таблицей.

## Общие элементы управления

Обе вкладки используют одни и те же фильтры из `src/features/filters`:

- `usePersistedFilters(storageKey, defaults, numeric)` — фильтры вкладки в `localStorage`: значения с подставленными значениями по умолчанию (фильтр, добавленный позже, берёт своё значение по умолчанию), числа числовых полей (`values`) и `valid` — все заполненные поля читаются; при неверном поле запрос не отправляется. Сохранённое значение принимается, только если известные ключи имеют типы значений по умолчанию, иначе фильтры начинаются с пустых. Чистые функции — `filtersModel.ts` (тест `tests/features/filters/filtersModel.test.mjs`), разбор по единицам — `numericUnits.ts` (`%` — `parsePercent`, `$` — `parseUsdAmount`).
- `FilterBar` — строка фильтров: `CompactFilter`, выпадающий список типа актива «Все активы / Крипта / Акции / Сырьё / Прочее» (`SelectMenu`, выбранный тип — в акценте, как заданный фильтр; варианты — `ASSET_FILTER_OPTIONS` в `filtersModel.ts`; «Все» не передаёт параметр, неизвестное сохранённое значение читается как «Все»), `afterAssetType` — элементы сразу после типа актива (`FavoritesToggle`, `HiddenCoinsMenu`), числовые чипы по описанию полей (`NumericFilterSpec`: ключ, единица, полное и короткое название, `id` текста ошибки), кнопки вкладки (`children`, например «= Равные интервалы») и `ResetButton`.
- `NumericFilter` (`FilterControls.tsx`) — числовой фильтр-чип: короткая подпись («APR от»), поле растёт по тексту, `%` после значения или `$` перед ним (`unit`). Заданное значение — `data-active`, неверное — `data-invalid` с подсказкой.
- `ResetButton` (`FilterControls.tsx`) — «Сбросить», рендерится, только если какой-то фильтр отличается от значения по умолчанию.

`RefreshControl` (`src/features/arbitrage/RefreshControl.tsx`) — «обновлено N назад» с состоянием «пауза» / «остановлено», выпадающий список частоты автообновления (`SelectMenu`, нейтральный: 3 с / 5 с / 10 с / 30 с, меню выровнено по правому краю) и кнопка ⏸/▶. Частота общая для всех страниц: `useRefreshInterval` и `setRefreshInterval` (`src/features/refresh/useRefreshInterval.ts`) хранят её в `localStorage` (`STORAGE_KEYS.refreshInterval`) и сообщают об изменении всем подписчикам и другим вкладкам; допустимые значения и разбор сохранённого — `refreshIntervalModel.ts` (тест `tests/features/refresh/refreshIntervalModel.test.mjs`). Чаще 3 с не предлагается: бэкенд обновляет котировки раз в 3 секунды. Пауза («остановлено») не сохраняется. Стаканы терминалов обновляются своим таймером раз в 2 с.

## Связанные заметки

- [[ArbitrageTable]]
- [[CompactFilter]]
- [[index|Frontend Components]]
