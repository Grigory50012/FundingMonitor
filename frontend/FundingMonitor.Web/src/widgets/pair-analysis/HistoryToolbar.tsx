import type { HistoryChartView } from "../../features/historical-rates/historyChartData";
import { formatPercent } from "../../shared/lib/format";
import { SegmentedControl } from "../../shared/ui/SegmentedControl";
import { PERIODS } from "../../types";
import { TIME_RANGES, type TimeRangeType } from "../../types/history";
import type { PeriodAverage } from "./pairAnalysisModel";

const VIEW_OPTIONS: { value: HistoryChartView; label: string; title: string }[] = [
  { value: "spread", label: "Спред", title: "Спред APR: Short − Long" },
  { value: "cumulative", label: "Накоплено", title: "Сколько пара заработала на фандинге с начала периода, % от размера позиции (без комиссий)" },
  { value: "exchanges", label: "Биржи", title: "Ставки каждой биржи" },
];

const PERIOD_OPTIONS = TIME_RANGES.map((range) => ({
  value: range.value,
  label: PERIODS.find((period) => period.days === range.days)?.label ?? range.label,
}));

const signedColor = (value: number) =>
  value > 0 ? "var(--tg-positive)" : value < 0 ? "var(--tg-negative)" : undefined;

/**
 * Switches over the history chart: view and its period summary on the left, period on the right.
 * Views need a direction; without one the chart shows exchanges and there is nothing to switch.
 */
export function HistoryToolbar({ hasDirection, view, onViewChange, average, sinceEntry = null, fromEntry = null, timeRange, onTimeRangeChange }: {
  hasDirection: boolean;
  view: HistoryChartView;
  onViewChange: (view: HistoryChartView) => void;
  average: PeriodAverage | null;
  /** Funding earned since the user's entry: replaces the period total of the cumulative view. */
  sinceEntry?: number | null;
  /** Position page: the toggle that starts the chart at the entry; choosing a period turns it off. */
  fromEntry?: { on: boolean; onChange: (on: boolean) => void } | null;
  timeRange: TimeRangeType;
  onTimeRangeChange: (range: TimeRangeType) => void;
}) {
  return (
    <div className="mb-2 flex flex-wrap items-center justify-between gap-3">
      <div className="flex flex-wrap items-center gap-3">
        {hasDirection && (
          <SegmentedControl ariaLabel="Вид графика" value={view} onChange={onViewChange} options={VIEW_OPTIONS} />
        )}
        {hasDirection && view === "spread" && average && (
          <span className="shrink-0 text-xs text-[var(--tg-text-secondary)] tabular-nums"
            title={`Средний спред APR ${average.fromEntry ? "с момента входа" : `за ${average.label}`} — пунктирная линия на графике${average.partial ? ". История неполная, значение занижено" : ""}`}>
            <span aria-hidden="true" className="mr-1.5 inline-block w-4 border-t border-dashed border-white/55 align-middle" />
            ср. {average.fromEntry ? "с входа" : `за ${average.label}`}:{" "}
            <span style={{ color: signedColor(average.value) }}>
              {average.value > 0 ? "+" : ""}{formatPercent(average.value)}
            </span>
            {average.partial && "*"}
          </span>
        )}
        {hasDirection && view === "cumulative" && sinceEntry != null && (
          <span className="shrink-0 text-xs text-[var(--tg-text-secondary)] tabular-nums"
            title="Фандинг позиции с момента входа: получено на Short минус заплачено на Long, % от размера позиции. Без комиссий и разницы цен">
            с входа:{" "}
            <span style={{ color: signedColor(sinceEntry) }}>
              {sinceEntry > 0 ? "+" : ""}{formatPercent(sinceEntry, { minimumFractionDigits: 3, maximumFractionDigits: 3 })}
            </span>
          </span>
        )}
        {hasDirection && view === "cumulative" && sinceEntry == null && average && (
          <span className="shrink-0 text-xs text-[var(--tg-text-secondary)] tabular-nums"
            title={`Фандинг пары за ${average.label}: получено на Short минус заплачено на Long, % от размера позиции. Без комиссий и разницы цен${average.partial ? ". История неполная" : ""}`}>
            итого за {average.label}:{" "}
            <span style={{ color: signedColor(average.total) }}>
              {average.total > 0 ? "+" : ""}{formatPercent(average.total, { minimumFractionDigits: 3, maximumFractionDigits: 3 })}
            </span>
            {average.partial && "*"}
          </span>
        )}
      </div>
      <div className="ml-auto flex max-w-full flex-wrap items-center justify-end gap-3">
        {fromEntry && (
          <button type="button" className="dashboard-control font-normal" aria-pressed={fromEntry.on}
            onClick={() => fromEntry.onChange(!fromEntry.on)}
            title="Показывать графики только с момента входа в позицию; выбор периода выключает">
            С входа
          </button>
        )}
        {/* While «с входа» is on the period is not used: dimmed, and choosing one turns the toggle off. */}
        <div className={`max-w-full overflow-x-auto ${fromEntry?.on ? "opacity-50" : ""}`}>
          <SegmentedControl ariaLabel="Период истории" value={timeRange} onChange={onTimeRangeChange} options={PERIOD_OPTIONS} />
        </div>
      </div>
    </div>
  );
}
