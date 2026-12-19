import { useEffect, useMemo } from "react";
import { useLocation, useNavigate, useParams, useSearchParams } from "react-router";
import type { ArbitrageRow } from "../../features/arbitrage/arbitrageRowModel";
import { useArbitrageRates } from "../../features/arbitrage/useArbitrageRates";
import { useFuturesArbitrage } from "../../features/arbitrage/useFuturesArbitrage";
import { calculateAprStats } from "../../features/historical-rates/aprStats";
import type { HistoryChartView } from "../../features/historical-rates/historyChartData";
import { filterHistoryByExchange, specialRateMarks, splitSpecialRates } from "../../features/historical-rates/historyChartModel";
import { useHistoryRates } from "../../features/historical-rates/useHistoryRates";
import { STORAGE_KEYS } from "../../config/storageKeys";
import { useLocalStorage } from "../../shared/hooks/useLocalStorage";
import { PERIODS, type ExchangeType } from "../../types";
import { TIME_RANGES, type TimeRangeType } from "../../types/history";
import { startDashboardRefresh } from "../dashboard/dashboardRefresh";
import {
  buildHistoryLegs, currentRates, intervalHoursByExchange, intervalMarks, liveLegs, periodAverage, resolveDirection, symbolsByExchange,
} from "./pairAnalysisModel";
import { arbitragePath, findPairRow, parsePairParams, parseTab, readPairRouteState } from "./pairRoute";

const DAY_MS = 86_400_000;
const MINUTE_MS = 60_000;
/** The longest chart period and APR window (the APR table shows every window at once), plus a
 *  day, so the payment before the window is known. */
const HISTORY_DAYS = Math.max(...PERIODS.map((period) => period.days)) + 1;

/** Data of the pair analysis page: the pair from the address, its live row, history and chart settings. */
export function usePairAnalysis() {
  const params = useParams();
  const [searchParams] = useSearchParams();
  const location = useLocation();
  const navigate = useNavigate();
  const tab = parseTab(searchParams.get("tab"));
  const { pair, valid: validPair } = parsePairParams(params);
  const coin = pair.symbol.replace(/-USDT$/, "");
  const exchanges = useMemo(() => [pair.exchangeA, pair.exchangeB] as ExchangeType[], [pair.exchangeA, pair.exchangeB]);
  const routeState = readPairRouteState(location.state);

  // Every row of the coin, without the main table's filters: the pair stays visible even if they hide it.
  const fundingRows = useArbitrageRates({ symbol: pair.symbol }, validPair);
  const refreshFunding = fundingRows.refresh;
  useEffect(() => startDashboardRefresh(() => {
    if (validPair) void refreshFunding({ cancelRefetch: false });
  }), [validPair, refreshFunding]);
  const futuresRows = useFuturesArbitrage({ symbol: pair.symbol }, validPair && tab === "futures", true);
  const fundingRow = findPairRow(fundingRows.data, pair);
  const futuresRow = findPairRow(futuresRows.data ?? [], pair);
  const panelRow: ArbitrageRow | undefined = tab === "futures" ? futuresRow : fundingRow;
  const panelLoading = tab === "futures" ? futuresRows.isPending && validPair : fundingRows.isLoading;
  const direction = resolveDirection(panelRow ?? fundingRow, routeState);

  const history = useHistoryRates(validPair ? {
    symbol: pair.symbol,
    symbolByExchange: symbolsByExchange(panelRow ?? fundingRow, routeState.legs),
    exchanges,
    days: HISTORY_DAYS,
  } : undefined);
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

  // Back to the table as it was; a pair opened by a link has no table behind it.
  const goBack = () => {
    if (location.key !== "default") navigate(-1);
    else navigate(arbitragePath(tab));
  };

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

  const periodDays = TIME_RANGES.find((range) => range.value === timeRange)?.days ?? 1;
  const now = Date.now();
  const periodStart = now - periodDays * DAY_MS;
  const historyLegs = buildHistoryLegs({
    direction,
    live: liveLegs(fundingRow),
    saved: routeState.legs,
    history: regularHistory,
    symbol: pair.symbol,
    periodStart,
    now,
  });
  const periodLabel = PERIODS.find((period) => period.days === periodDays)?.label;

  return {
    tab, validPair, coin, exchanges,
    panelRow, panelLoading, direction, goBack,
    history, chartHistory, aprStats, historyLegs, specialRates,
    intervalMarks: intervalMarks({ legs: historyLegs, history: regularHistory, exchanges, periodStart, now }),
    intervalHoursByExchange: intervalHoursByExchange(historyLegs),
    currentRates: currentRates(fundingRows.data, pair.symbol, exchanges),
    currentUpdatedAt: fundingRows.updatedAt || undefined,
    average: periodAverage(aprStats, periodLabel, direction),
    timeRange, setTimeRange, chartView, setChartView,
    errorMessage: history.error ?? (panelRow ? null : fundingRows.error),
  };
}
