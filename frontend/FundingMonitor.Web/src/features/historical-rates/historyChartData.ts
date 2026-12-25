import type { ExchangeType, HistoricalFundingRateDto } from "../../types";
import { findPayment, toRateSeries, valueBounds, type SpecialRateMark } from "./historyChartModel";
import { orderHistoryExchanges, type HistoryDirection } from "./historySeriesPresentation";
import { niceTicks } from "./niceTicks";
import { annualize, buildCumulativeSeries, buildSpreadSeries, intervalTransitions, paymentIntervals, type CumulativePoint, type RatePoint, type SpreadPoint } from "./spreadSeries";

export type HistoryChartView = "spread" | "cumulative" | "exchanges";

export type CurrentFundingRate = {
  exchange: ExchangeType;
  rate: number;
  intervalHours: number | null;
  nextFundingTime: number | null;
};

/** Live rate of a leg placed at "now". */
export type CurrentPoint = RatePoint & { intervalHours: number | null; nextFundingTime: number | null };

/** A special rate drawn as a star on the line: at the line's point of its minute (or the last before). */
export type SpecialRatePoint = { mark: SpecialRateMark; ts: number; value: number; exchangeIndex: number };

export type AverageSpread = { value: number; label: string; partial: boolean };

export type HistoryChartInput = {
  /** History of the selected exchanges; may reach before the period, it is cut here. */
  data: HistoricalFundingRateDto[];
  selectedExchanges: ExchangeType[];
  direction: HistoryDirection;
  periodDays: number;
  intervalHoursByExchange?: Partial<Record<ExchangeType, number>>;
  /** Live funding rates of the pair (rate in percent per payment). */
  currentRates?: CurrentFundingRate[];
  /** When the live rates were fetched (ms). */
  currentUpdatedAt?: number;
  /** Spread and cumulative need a direction; without one the chart falls back to exchanges. */
  view: HistoryChartView;
  averageSpread?: AverageSpread | null;
  /** One-off rates for corporate events, kept out of `data`: marked at the time axis. */
  specialRates?: readonly SpecialRateMark[];
  /** Entry of the user's position (ms): the hover names the first point «Вход» when the chart starts at it. */
  entryAt?: number | null;
  /** Start of the chart instead of `now − periodDays`, e.g. the entry with «с входа» on. */
  rangeStart?: number | null;
  now: number;
};

/** Live rates older than this are drawn faded. */
const STALE_CURRENT_MS = 3 * 60_000;
const DAY_MS = 86_400_000;
/** Room right of "now", so the live-rate point is not clipped by the plot edge. */
const RIGHT_PADDING = 0.015;

/** Everything the history chart draws, for one moment `now`. */
export function buildHistoryChart(input: HistoryChartInput) {
  const { data, direction, intervalHoursByExchange, currentUpdatedAt, now: to } = input;
  const from = input.rangeStart ?? to - input.periodDays * DAY_MS;
  const domainEnd = to + (to - from) * RIGHT_PADDING;

  const exchanges = orderHistoryExchanges(input.selectedExchanges, direction);
  // Intervals (and the spread) are computed on the whole history, so the first
  // payment of the period gets its interval from the payment before it.
  const fullSeries = exchanges.map((exchange) => toRateSeries(data, exchange, to));
  const firstInPeriod = fullSeries.map((points) => points.findIndex(({ ts }) => ts >= from));
  const series = fullSeries.map((points, index) => firstInPeriod[index] < 0 ? [] : points.slice(firstInPeriod[index]));
  const allIntervals = fullSeries.map((points, index) => paymentIntervals(points, intervalHoursByExchange?.[exchanges[index]]));
  const inPeriod = <T,>(values: T[], index: number) => firstInPeriod[index] < 0 ? [] : values.slice(firstInPeriod[index]);
  const intervals = allIntervals.map(inPeriod);
  const transitions = allIntervals.map((all, index) => inPeriod(intervalTransitions(all, intervalHoursByExchange?.[exchanges[index]]), index));
  const currentStale = currentUpdatedAt == null || to - currentUpdatedAt > STALE_CURRENT_MS;
  const currents: (CurrentPoint | undefined)[] = exchanges.map((exchange) => {
    const live = input.currentRates?.find((item) => item.exchange === exchange);
    return live && Number.isFinite(live.rate)
      ? { ts: to, rate: live.rate, intervalHours: live.intervalHours, nextFundingTime: live.nextFundingTime }
      : undefined;
  });

  const shortIndex = direction ? exchanges.indexOf(direction.short as ExchangeType) : -1;
  const longIndex = direction ? exchanges.indexOf(direction.long as ExchangeType) : -1;
  const pairView = shortIndex >= 0 && longIndex >= 0;
  const view: HistoryChartView = pairView ? input.view : "exchanges";

  const entryAt = input.entryAt != null && Number.isFinite(input.entryAt) && input.entryAt <= to ? input.entryAt : null;
  const cumulativePoints: CumulativePoint[] = view === "cumulative"
    ? buildCumulativeSeries(fullSeries[shortIndex], fullSeries[longIndex], from)
    : [];
  const spreadPoints: SpreadPoint[] = view === "spread"
    ? buildSpreadSeries(fullSeries[shortIndex], fullSeries[longIndex], {
        short: intervalHoursByExchange?.[exchanges[shortIndex]],
        long: intervalHoursByExchange?.[exchanges[longIndex]],
      }).filter(({ ts }) => ts >= from)
    : [];
  const shortCurrent = view === "spread" ? currents[shortIndex] : undefined;
  const longCurrent = view === "spread" ? currents[longIndex] : undefined;
  const shortCurrentApr = shortCurrent ? annualize(shortCurrent.rate, shortCurrent.intervalHours) : null;
  const longCurrentApr = longCurrent ? annualize(longCurrent.rate, longCurrent.intervalHours) : null;
  const currentSpread = shortCurrentApr != null && longCurrentApr != null
    ? { ts: to, spread: shortCurrentApr - longCurrentApr } : undefined;
  const average = view === "spread" && input.averageSpread && Number.isFinite(input.averageSpread.value)
    ? input.averageSpread : null;

  const pointsInPeriod = view === "spread" ? spreadPoints.length
    : view === "cumulative" ? cumulativePoints.length
    : Math.max(0, ...series.map((points) => points.length));
  const values = view === "spread"
    ? [...spreadPoints.map(({ spread }) => spread), currentSpread?.spread, average?.value]
    : view === "cumulative" ? cumulativePoints.map(({ total }) => total)
    : [...series.flat(), ...currents].map((point) => point?.rate);
  const bounds = valueBounds(values);
  const { domain: valueDomain, ticks: valueTicks } = niceTicks(bounds.min, bounds.max);

  const specialRates = (input.specialRates ?? [])
    .filter(({ exchange, ts }) => exchanges.includes(exchange as ExchangeType) && ts >= from && ts <= to);

  // The special rate itself is not on the line (−11.57% would stretch the scale): its star sits on
  // the point the line has at that minute — the exchange's payment, the spread or the running total.
  const specialPoints: SpecialRatePoint[] = specialRates.flatMap((mark) => {
    const exchangeIndex = exchanges.indexOf(mark.exchange as ExchangeType);
    const point = view === "spread" ? spreadPoints[findPayment(spreadPoints, mark.ts)]
      : view === "cumulative" ? cumulativePoints[findPayment(cumulativePoints, mark.ts)]
      : series[exchangeIndex][findPayment(series[exchangeIndex], mark.ts)];
    if (!point) return [];
    const value = "spread" in point ? point.spread : "total" in point ? point.total : point.rate;
    return [{ mark, ts: point.ts, value, exchangeIndex }];
  });

  const noHistory = series.every((points) => points.length === 0);
  const noPairData = (view === "spread" && spreadPoints.length === 0 && !currentSpread) ||
    (view === "cumulative" && cumulativePoints.length <= 1);
  // Right after the entry the period has no payments yet, though the pair has history before it.
  const nothingSinceEntry = view === "cumulative" && entryAt === from && cumulativePoints.length <= 1 &&
    fullSeries.some((points) => points.length > 0);
  const empty = nothingSinceEntry ? "С входа ещё не было выплат"
    : noHistory ? "Нет исторических данных для отображения"
    : noPairData ? "Нет данных по обеим биржам за этот период" : null;

  return {
    view, direction, intervalHoursByExchange, currentUpdatedAt, currentStale,
    from, to, domainEnd,
    exchanges, series, intervals, transitions, currents, shortIndex, longIndex,
    spreadPoints, currentSpread, shortCurrent, longCurrent, shortCurrentApr, longCurrentApr, average,
    cumulativePoints, entryAt, specialRates, specialPoints,
    pointsInPeriod, valueDomain, valueTicks,
    /** Middle of the Y range: the tooltip moves away from values above it. */
    plotMiddle: (valueDomain[0] + valueDomain[1]) / 2,
    /** Message instead of the chart when there is nothing to draw. */
    empty,
  };
}

export type HistoryChart = ReturnType<typeof buildHistoryChart>;

/**
 * Funding a Short/Long pair has earned since `start`, % of the position size: received on the short
 * minus paid on the long, over the payments after `start`. Null without a direction.
 */
export function fundingSince(data: readonly HistoricalFundingRateDto[], direction: HistoryDirection, start: number, now: number): number | null {
  if (!direction) return null;
  const points = buildCumulativeSeries(
    toRateSeries(data, direction.short as ExchangeType, now), toRateSeries(data, direction.long as ExchangeType, now), start);
  return points.at(-1)!.total;
}
