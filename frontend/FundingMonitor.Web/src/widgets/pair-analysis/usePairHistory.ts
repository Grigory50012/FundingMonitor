import { useMemo } from "react";
import { calculateAprStats } from "../../features/historical-rates/aprStats";
import { fundingSince, type HistoryChartView } from "../../features/historical-rates/historyChartData";
import { filterHistoryByExchange, specialRateMarks, splitSpecialRates } from "../../features/historical-rates/historyChartModel";
import { useHistoryRates } from "../../features/historical-rates/useHistoryRates";
import { STORAGE_KEYS } from "../../config/storageKeys";
import { useLocalStorage } from "../../shared/hooks/useLocalStorage";
import { PERIODS, type ExchangeType, type FundingArbitrageDto } from "../../types";
import { TIME_RANGES, type TimeRangeType } from "../../types/history";
import {
  buildHistoryLegs, currentRates, intervalHoursByExchange, intervalMarks, averageSince, liveLegs, periodAverage, type Direction,
} from "./pairAnalysisModel";
import type { PairLeg } from "./pairRoute";

const DAY_MS = 86_400_000;
const MINUTE_MS = 60_000;
/** The longest chart period and APR window (the APR table shows every window at once), plus a
 *  day, so the payment before the window is known. */
const MAX_PERIOD_DAYS = Math.max(...PERIODS.map((period) => period.days));
const HISTORY_DAYS = MAX_PERIOD_DAYS + 1;

export type PairHistoryInput = {
  symbol: string;
  exchanges: ExchangeType[];
  enabled: boolean;
  direction: Direction | null;
  /** The live funding row of the pair: legs, intervals and the current rates on the chart. */
  liveRow: FundingArbitrageDto | undefined;
  symbolByExchange: Record<string, string>;
  /** Legs remembered when the pair was opened, for history while it has no live row. */
  savedLegs?: PairLeg[];
  /** Rows to take the current rates of the exchanges from. */
  currentRows: readonly FundingArbitrageDto[];
  currentUpdatedAt?: number;
  /** Entry of the user's position (ms): the cumulative view and its total count from it. */
  entryAt?: number | null;
};

/** History of a pair for the chart and the APR table, with the chart settings saved in the browser. */
export function usePairHistory(input: PairHistoryInput) {
  const { symbol, exchanges, enabled, direction, liveRow, symbolByExchange, savedLegs, currentRows } = input;
  const history = useHistoryRates(enabled ? { symbol, symbolByExchange, exchanges, days: HISTORY_DAYS } : undefined);
  const [timeRange, setTimeRange] = useLocalStorage<TimeRangeType>(
    STORAGE_KEYS.timeRange,
    "1d",
    (value) => TIME_RANGES.some((range) => range.value === value),
  );
  const [chartView, setChartView] = useLocalStorage<HistoryChartView>(
    STORAGE_KEYS.historyViewMode,
    "spread",
    (value) => value === "spread" || value === "cumulative" || value === "exchanges",
  );

  // One-off rates for corporate events (Binance TradFi dividends) are not funding: the lines, spread,
  // APR and intervals use regular payments only, and the chart marks the special ones apart.
  const { regular: regularHistory, special: specialHistory } = useMemo(() => splitSpecialRates(history.data),
    [history.data]);
  const chartHistory = useMemo(() => filterHistoryByExchange(regularHistory, exchanges),
    [regularHistory, exchanges]);
  const specialRates = useMemo(() => specialRateMarks(filterHistoryByExchange(specialHistory, exchanges)),
    [specialHistory, exchanges]);

  // APR is computed from the same history as the chart, over rolling windows.
  // Recomputed when the history changes and once a minute as the windows slide.
  const aprMinute = Math.floor(Date.now() / MINUTE_MS);
  const aprStats = useMemo(() => calculateAprStats(chartHistory, PERIODS, aprMinute * MINUTE_MS),
    [chartHistory, aprMinute]);

  const [fromEntrySaved, setFromEntry] = useLocalStorage(STORAGE_KEYS.historyFromEntry, false, (value) => typeof value === "boolean");
  const periodDays = TIME_RANGES.find((range) => range.value === timeRange)?.days ?? 1;
  const now = Date.now();
  const entryAt = input.entryAt != null && Number.isFinite(input.entryAt) && input.entryAt < now ? input.entryAt : null;
  // «С входа» needs the entry inside the loaded history; the longest period is its limit.
  const canFromEntry = entryAt != null && now - entryAt <= MAX_PERIOD_DAYS * DAY_MS;
  const fromEntry = canFromEntry && fromEntrySaved;
  const periodStart = fromEntry ? entryAt : now - periodDays * DAY_MS;
  const historyLegs = buildHistoryLegs({
    direction,
    live: liveLegs(liveRow),
    saved: savedLegs,
    history: regularHistory,
    symbol,
    periodStart,
    now,
  });
  const periodLabel = PERIODS.find((period) => period.days === periodDays)?.label;
  /** Funding earned since the entry, % of the position size; null outside a position. */
  const sinceEntry = entryAt != null ? fundingSince(chartHistory, direction, entryAt, now) : null;

  return {
    history, chartHistory, aprStats, historyLegs, specialRates,
    intervalMarks: intervalMarks({ legs: historyLegs, history: regularHistory, exchanges, periodStart, now }),
    intervalHoursByExchange: intervalHoursByExchange(historyLegs),
    currentRates: currentRates(currentRows, symbol, exchanges),
    currentUpdatedAt: input.currentUpdatedAt || undefined,
    average: fromEntry ? averageSince(sinceEntry, entryAt, now) : periodAverage(aprStats, periodLabel, direction),
    entryAt,
    sinceEntry,
    /** The chart starts at the entry: the toggle is shown only on a position page with a recent enough entry. */
    canFromEntry,
    fromEntry,
    setFromEntry,
    /** Choosing a period turns «с входа» off. */
    setTimeRange: (range: TimeRangeType) => { setTimeRange(range); setFromEntry(false); },
    timeRange, chartView, setChartView,
  };
}

export type PairHistory = ReturnType<typeof usePairHistory>;

