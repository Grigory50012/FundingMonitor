export type RatePoint = { ts: number; rate: number };

export type LegValue = {
  /** Time of the payment the value comes from. */
  ts: number;
  /** Funding rate of that payment, percent. */
  rate: number;
  intervalHours: number | null;
  apr: number | null;
  /** Set on the one-off payment between two schedules: Binance 8 h → 1 h paid once after 5 h. */
  transition?: IntervalTransition | null;
};

export type IntervalTransition = { fromHours: number; toHours: number };

export type SpreadPoint = { ts: number; spread: number; short: LegValue; long: LegValue };

const HOUR_MS = 3_600_000;
/** The longest regular funding interval; a longer gap means missing history, not an interval. */
const MAX_INTERVAL_HOURS = 8;

export function annualize(rate: number, intervalHours: number | null | undefined) {
  return intervalHours != null && intervalHours > 0 ? rate * (24 / intervalHours) * 365 : null;
}

/**
 * Interval of every payment: the gap to the previous payment (the first one
 * uses the gap to the next). Gaps longer than 8h are holes in the history, so
 * the neighbouring interval or the fallback is used instead.
 */
export function paymentIntervals(points: readonly RatePoint[], fallbackHours?: number | null) {
  // Rounded to 0.01h: payment stamps have millisecond jitter (Binance 08:00:00.001), and 3.9999994h
  // instead of 4h would turn equal rates into a tiny spread.
  const gaps = points.map((point, index) => index > 0 ? Math.round((point.ts - points[index - 1].ts) / HOUR_MS * 100) / 100 : null);
  const valid = (hours: number | null) => hours != null && hours > 0 && hours <= MAX_INTERVAL_HOURS + 0.5 ? hours : null;
  const intervals: (number | null)[] = [];
  for (let index = 0; index < points.length; index++) {
    const own = valid(index > 0 ? gaps[index] : gaps[1] ?? null);
    intervals.push(own ?? intervals[index - 1] ?? fallbackHours ?? null);
  }
  return intervals;
}

/**
 * For every payment, the schedule change it bridges, if any: its own gap differs both from the
 * interval before it and from the one after it (the next payment's, or `nextHours` for the last),
 * and those two differ. A missed payment between equal intervals is a hole, not a transition.
 */
export function intervalTransitions(intervals: readonly (number | null)[], nextHours?: number | null): (IntervalTransition | null)[] {
  return intervals.map((own, index) => {
    const before = index > 0 ? intervals[index - 1] : null;
    const after = index + 1 < intervals.length ? intervals[index + 1] : nextHours ?? null;
    return own != null && before != null && after != null && own !== before && own !== after && before !== after
      ? { fromHours: before, toHours: after }
      : null;
  });
}

/**
 * APR spread Short − Long at every payment time of either leg, using the latest
 * payment of each leg at or before that time — the same values the tooltip of
 * the exchanges view shows. Starts once both legs have a payment.
 */
export function buildSpreadSeries(
  short: readonly RatePoint[],
  long: readonly RatePoint[],
  fallback: { short?: number | null; long?: number | null } = {},
): SpreadPoint[] {
  const legValues = (points: readonly RatePoint[], fallbackHours?: number | null): LegValue[] => {
    const intervals = paymentIntervals(points, fallbackHours);
    const transitions = intervalTransitions(intervals, fallbackHours);
    return points.map(({ ts, rate }, index) => ({
      ts, rate, intervalHours: intervals[index], apr: annualize(rate, intervals[index]), transition: transitions[index],
    }));
  };
  const shortValues = legValues(short, fallback.short);
  const longValues = legValues(long, fallback.long);
  // Payments are matched to the second: Binance may stamp 12:00:00.003 while Bybit stamps
  // 12:00:00.000, and the 3 ms between them would pair the new rate of one leg with the old
  // rate of the other (the backend's HistoricalSpreadCalculator does the same).
  const toSecond = (ts: number) => Math.floor(ts / 1000) * 1000;
  const times = [...new Set([...short, ...long].map(({ ts }) => toSecond(ts)))].sort((a, b) => a - b);

  const result: SpreadPoint[] = [];
  let shortIndex = -1;
  let longIndex = -1;
  for (const ts of times) {
    while (shortIndex + 1 < shortValues.length && toSecond(shortValues[shortIndex + 1].ts) <= ts) shortIndex++;
    while (longIndex + 1 < longValues.length && toSecond(longValues[longIndex + 1].ts) <= ts) longIndex++;
    const shortValue = shortValues[shortIndex];
    const longValue = longValues[longIndex];
    if (shortValue?.apr == null || longValue?.apr == null) continue;
    result.push({ ts, spread: shortValue.apr - longValue.apr, short: shortValue, long: longValue });
  }
  return result;
}

/**
 * Funding accrued since `start` (the user's entry), drawn over a period that begins at `from`: an entry
 * inside the period starts the line at 0; an earlier one starts it at `from` with what was accrued by then.
 */
export function buildCumulativeSince(short: readonly RatePoint[], long: readonly RatePoint[], start: number, from: number): CumulativePoint[] {
  const all = buildCumulativeSeries(short, long, start);
  if (start >= from) return all;
  const before = all.filter(({ ts }) => ts <= from).at(-1)!;
  return [{ ts: from, total: before.total, short: before.short, long: before.long }, ...all.filter(({ ts }) => ts > from)];
}

export type CumulativePoint = {
  ts: number;
  /** Funding earned by the pair since the period start, percent of position size. */
  total: number;
  /** Received on the short leg so far (Σ short rates). */
  short: number;
  /** Paid on the long leg so far (Σ long rates); subtracted from the total. */
  long: number;
  shortPayment?: number;
  longPayment?: number;
};

/**
 * Funding accrued by a Short/Long pair over (from, …]: every short payment adds
 * its rate, every long payment subtracts its rate. Starts at 0 at `from`, so the
 * last value equals the APR table's (Σshort − Σlong) for the same window.
 */
export function buildCumulativeSeries(short: readonly RatePoint[], long: readonly RatePoint[], from: number): CumulativePoint[] {
  const byTime = new Map<number, { shortPayment?: number; longPayment?: number }>();
  for (const { ts, rate } of short) {
    if (ts <= from) continue;
    const entry = byTime.get(ts) ?? {};
    entry.shortPayment = (entry.shortPayment ?? 0) + rate;
    byTime.set(ts, entry);
  }
  for (const { ts, rate } of long) {
    if (ts <= from) continue;
    const entry = byTime.get(ts) ?? {};
    entry.longPayment = (entry.longPayment ?? 0) + rate;
    byTime.set(ts, entry);
  }

  const result: CumulativePoint[] = [{ ts: from, total: 0, short: 0, long: 0 }];
  let shortSum = 0;
  let longSum = 0;
  for (const [ts, payments] of [...byTime].sort(([a], [b]) => a - b)) {
    shortSum += payments.shortPayment ?? 0;
    longSum += payments.longPayment ?? 0;
    result.push({ ts, total: shortSum - longSum, short: shortSum, long: longSum, ...payments });
  }
  return result;
}
