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
  onUpdatedAt: (updatedAt: number) => void;
  onHoverChange: (hovered: boolean) => void;
}
```

## Поведение

- Данные — `GET /api/v1/Arbitrage/futures` (`FuturesArbitrageDto[]`) через собственный `useQuery`, не через общий таймер dashboard. `refetchInterval` — 5 секунд, пока `autoRefresh` (автообновление включено и курсор не над таблицей); иначе опрос остановлен. Обновления при возврате во вкладку нет.
- Фильтры: монета и биржи (`CompactFilter`), тип актива (`assetType`), «Спред цены от» (`minPriceSpreadPercent`), «Расход APR до» (`maxAdverseAprPercent`), «Объём от» (`minVolume24hUsd`, суммы вида `500K`, `1,5M`), «Сбросить» — общая строка `FilterBar` с описанием числовых полей `NUMERIC_FILTERS`, состояние — `usePersistedFilters`. Сохраняются в `localStorage` под ключом `arbitrage.futures.filters`, отдельно от фильтров фандинга. При неверном значении запрос не отправляется и вместо таблицы показывается «Введите число от 0»; при ошибке загрузки — «Не удалось загрузить арбитраж фьючерсов».
- Таблица — `ArbitrageTable` с `futures`: 5 колонок «Символ», «Биржи», «Цена в стакане», «Спред цены», «APR фандинга» (цветной: зелёный — в плюс, красный — в минус). Основная пара монеты и сортировка по умолчанию — по `priceSpreadPercent`. Из знаков под символом — только `DEL` (делистинг ноги), без минимальной ширины 1100 px. Сортировка, страница и размер страницы хранятся в отдельных ключах `arbitrage.futures.tableSort`, `arbitrage.futures.page`, `arbitrage.futures.pageSize`.
- Клик по строке вызывает `onSelect`: `DashboardPage` открывает страницу анализа пары с `?tab=futures` — в панели пары строка фьючерсов. Запрос — `useFuturesArbitrage` (`useFuturesArbitrage.ts`), его же использует страница пары с фильтром по монете.
- `onUpdatedAt` передаёт время данных в `RefreshControl` шапки; `onHoverChange` ставит общее автообновление на паузу, пока курсор над таблицей.

## Общие элементы управления

Обе вкладки используют одни и те же фильтры из `src/features/filters`:

- `usePersistedFilters(storageKey, defaults, numeric)` — фильтры вкладки в `localStorage`: значения с подставленными значениями по умолчанию (фильтр, добавленный позже, берёт своё значение по умолчанию), числа числовых полей (`values`) и `valid` — все заполненные поля читаются; при неверном поле запрос не отправляется. Сохранённое значение принимается, только если известные ключи имеют типы значений по умолчанию, иначе фильтры начинаются с пустых. Чистые функции — `filtersModel.ts` (тест `tests/filtersModel.test.mjs`), разбор по единицам — `numericUnits.ts` (`%` — `parsePercent`, `$` — `parseUsdAmount`).
- `FilterBar` — строка фильтров: `CompactFilter`, переключатель типа актива «Все · Крипта · Акции · Сырьё · Прочее» (`SegmentedControl`, варианты — `ASSET_FILTER_OPTIONS` в `filtersModel.ts`; «Все» не передаёт параметр, неизвестное сохранённое значение читается как «Все»), числовые чипы по описанию полей (`NumericFilterSpec`: ключ, единица, полное и короткое название, `id` текста ошибки), кнопки вкладки (`children`, например «= Равные интервалы») и `ResetButton`.
- `NumericFilter` (`FilterControls.tsx`) — числовой фильтр-чип: короткая подпись («APR от»), поле растёт по тексту, `%` после значения или `$` перед ним (`unit`). Заданное значение — `data-active`, неверное — `data-invalid` с подсказкой.
- `ResetButton` (`FilterControls.tsx`) — «Сбросить», рендерится, только если какой-то фильтр отличается от значения по умолчанию.

`RefreshControl` (`src/features/arbitrage/RefreshControl.tsx`) — «обновлено N назад» с состоянием «пауза» / «остановлено» и кнопка ⏸/▶ автообновления.

## Связанные заметки

- [[ArbitrageTable]]
- [[CompactFilter]]
- [[index|Frontend Components]]
