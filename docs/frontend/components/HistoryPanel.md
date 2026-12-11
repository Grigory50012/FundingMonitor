# HistoryPanel

График истории funding rates выбранной пары в секции «История ставок финансирования — {symbol}».

## Реальная реализация

```text
frontend/FundingMonitor.Web/src/features/historical-rates/HistoryChartPanel.tsx
```

## Props

```ts
type HistoryChartView = "spread" | "cumulative" | "exchanges";

interface HistoryPanelProps {
  /** History of the selected exchanges; may reach before the period, it is cut here. */
  data: HistoricalFundingRateDto[];
  selectedExchanges: ExchangeType[];
  direction: HistoryDirection; // { short: string; long: string } | null
  timeRange?: TimeRangeType;
  intervalHoursByExchange?: Partial<Record<ExchangeType, number>>;
  /** Live funding rates of the selected pair (rate in percent per payment). */
  currentRates?: CurrentFundingRate[];
  /** When the live rates were fetched (ms); older than 3 minutes is shown as stale. */
  currentUpdatedAt?: number;
  view?: HistoryChartView;
  /** APR spread over the selected period, as in the APR table; drawn as a dashed line. */
  averageSpread?: { value: number; label: string; partial: boolean } | null;
}
```

## Поведение

- Пара выбирается кликом по строке таблицы арбитража (обе вкладки): `DashboardPage` сохраняет символ, две биржи, направление Short/Long и интервалы выплат в основной фильтр (`STORAGE_KEYS.mainFilters`).
- Шапка секции (в `DashboardPage`): заголовок, под ним ноги `Short` / `Long` (цвета ролей `--tg-negative` / `--tg-positive`), `ExchangeLink` и интервал выплат; разные интервалы выделены оранжевым. Если интервал менялся, рядом пометка «(менялся)» с подсказкой, когда и как (например, «5 дек 08:00: 8ч → 4ч»); смену, о которой биржа сообщила заранее, подсказка помечает «(по данным биржи)».
- Справа в шапке: переключатель вида `SegmentedControl` «Спред / Накоплено / Биржи» (только при выбранном направлении; сохраняется в `STORAGE_KEYS.historyViewMode`, по умолчанию `spread`) и переключатель периода (`STORAGE_KEYS.timeRange`). В виде «Спред» рядом показан средний спред APR за период («ср. за …»), в виде «Накоплено» — итог фандинга пары за период («итого за …»); `*` — история неполная.
- Виды графика (Recharts):
  - «Спред» — спред APR Short − Long по выплатам (`buildSpreadSeries` в `spreadSeries.ts`; выплаты сторон сопоставляются с точностью до секунды, чтобы миллисекундный разброс меток бирж не давал ложных провалов), область окрашена выше и ниже нуля; средний спред за период — пунктирная линия;
  - «Накоплено» — сколько пара заработала на фандинге с начала периода, % от размера позиции, без комиссий (`buildCumulativeSeries`);
  - «Биржи» — линия ставки каждой биржи; линия Short толще. Без направления всегда показывается этот вид.
- Живые точки: текущие ставки пары (`currentRates` из `historyOpportunities`, обновляются общим 5-секундным таймером) рисуются пунктирным отрезком от последней выплаты до «сейчас». Если данные старше 3 минут (`STALE_CURRENT_MS`), отрезок и точка бледнее.
- Легенды над графиком нет: роли и цвета линий видны в подсказке при наведении и в таблице APR под графиком. Под графиком — только подпись часового пояса (например, `UTC+3`).
- Если данных за период нет — «Нет исторических данных для отображения» или «Нет данных по обеим биржам за этот период».
- Фильтрация по биржам выполняется до компонента: `DashboardPage` передаёт `filterHistoryByExchange(history.data, mainFilters.exchanges)` из `historyChartModel.ts`. Период обрезается внутри компонента.
- Данные загружает `useHistoryRates` через TanStack Query (по запросу на биржу под её символом, за последний 31 день: 30 дней самого длинного периода и окна APR плюс день до окна). Фоновое обновление запланировано на `HH:01` каждого часа; при возвращении во вкладку или восстановлении сети пропущенное обновление выполняется сразу. Если у биржи в загруженной истории нет выплаты, которой пора уже быть (последняя выплата плюс интервал между двумя последними, с запасом в минуту), история перезапрашивается каждую минуту, пока выплата не появится, но не дольше 6 часов после пропущенной выплаты (`isHistoryBehind`). Так график догоняет выплату, которую бэкенд собрал с опозданием, например после недоступности биржи: 11 декабря выплату FIGHT в 23:00 собрали только в 23:07, и без этого график ждал бы до 00:01.
- Успешно загруженные данные считаются свежими до ближайшего `HH:01`, а если выплата пропущена — одну минуту. Фоновый запрос сохраняет график на экране; после ошибки выполняются до трёх повторных попыток через 2, 4 и 8 секунд.
- Отдельной кнопки обновления нет. Скрытая вкладка не опрашивается по таймеру.

## Связанные заметки

- [[HistoryTable]]
- [[ArbitrageTable]]
- [[index|Frontend Components]]
- [[../../architecture/index|Архитектура]]
