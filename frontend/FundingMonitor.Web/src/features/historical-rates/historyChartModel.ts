import type { ExchangeType, HistoricalFundingRateDto } from "../../types";
import type { TimeRangeType } from "../../types/history";
import type { RatePoint } from "./spreadSeries";

const MINUTE_MS = 60_000;
const HOUR_MS = 3_600_000;
const DAY_MS = 86_400_000;
/** X labels closer than this overlap. */
const MIN_TICK_GAP_PX = 40;

const TICK_STEP_HOURS: Record<TimeRangeType, number> = {
  "1d": 4, "2d": 8, "3d": 8, "1w": 24, "2w": 48, "3w": 96, "1m": 96,
};

export type Timed = { ts: number };

export function filterHistoryByExchange(
  data: HistoricalFundingRateDto[],
  selectedExchanges: ExchangeType[],
) {
  if (selectedExchanges.length === 0) return data;
  return data.filter((item) => selectedExchanges.includes(item.exchange));
}

/**
 * Payments of one exchange up to `to`, oldest first: rate in percent, time rounded to the
 * minute, so the legs of a pair line up despite millisecond jitter of the stamps.
 */
export function toRateSeries(data: readonly HistoricalFundingRateDto[], exchange: ExchangeType, to: number): RatePoint[] {
  return data
    .filter((item) => item.exchange === exchange)
    .map((item) => ({ ts: Date.parse(item.fundingTime), rate: item.fundingRate * 100 }))
    .filter(({ ts }) => Number.isFinite(ts) && ts <= to)
    .map(({ ts, rate }) => ({ ts: Math.round(ts / MINUTE_MS) * MINUTE_MS, rate }))
    .sort((a, b) => a.ts - b.ts);
}

/** Index of the last point at or before `ts` in points sorted by time; -1 when there is none. */
export function findPayment(points: readonly Timed[], ts: number) {
  let lo = 0;
  let hi = points.length;
  while (lo < hi) {
    const mid = Math.floor((lo + hi) / 2);
    if (points[mid].ts <= ts) lo = mid + 1;
    else hi = mid;
  }
  return lo - 1;
}

/** Time of the point nearest to `ts` across all lists; on a tie the earlier one. */
export function findNearestTime(lists: readonly (readonly Timed[])[], ts: number) {
  let nearest: number | undefined;
  let nearestDistance = Infinity;
  for (const points of lists) {
    const index = findPayment(points, ts);
    for (const point of [points[index], points[index + 1]]) {
      if (!point) continue;
      const distance = Math.abs(point.ts - ts);
      if (distance < nearestDistance || (distance === nearestDistance && nearest != null && point.ts < nearest)) {
        nearest = point.ts;
        nearestDistance = distance;
      }
    }
  }
  return nearest;
}

/** Every `stepHours` from UTC midnight, skipping labels that would overlap. */
export function getUtcTicks(from: number, to: number, stepHours: number, plotWidth: number) {
  const step = stepHours * HOUR_MS;
  const ticks: number[] = [];
  for (let ts = Math.ceil(from / step) * step; ts <= to; ts += step) {
    const previous = ticks.at(-1);
    if (previous === undefined || (ts - previous) / (to - from) * plotWidth >= MIN_TICK_GAP_PX) {
      ticks.push(ts);
    }
  }
  return ticks;
}

/**
 * Local-time hours on every `stepHours / 24`-th day; an hour skipped by a daylight saving
 * change is left out. Labels keep clear of the plot edges and of each other.
 */
export function getTimeTicks(from: number, to: number, stepHours: number, plotWidth: number) {
  const start = new Date(from);
  const end = new Date(to);
  const firstDay = Date.UTC(start.getFullYear(), start.getMonth(), start.getDate()) / DAY_MS;
  const lastDay = Date.UTC(end.getFullYear(), end.getMonth(), end.getDate()) / DAY_MS;
  const stepDays = Math.max(1, stepHours / 24);
  const ticks: number[] = [];
  let previousX = -Infinity;

  for (let day = Math.ceil(firstDay / stepDays) * stepDays; day <= lastDay; day += stepDays) {
    const calendarDay = new Date(day * DAY_MS);
    for (let hour = 0; hour < 24; hour += stepHours) {
      const localTime = new Date(calendarDay.getUTCFullYear(), calendarDay.getUTCMonth(), calendarDay.getUTCDate(), hour);
      if (localTime.getHours() !== hour) continue;

      const ts = localTime.getTime();
      const x = (ts - from) / (to - from) * plotWidth;
      if (x >= MIN_TICK_GAP_PX && plotWidth - x >= MIN_TICK_GAP_PX && x - previousX >= MIN_TICK_GAP_PX) {
        ticks.push(ts);
        previousX = x;
      }
    }
  }
  return ticks;
}

/** Periods up to 3 days are labelled by hours, longer ones by local days. */
export function isShortPeriod(periodDays: number) {
  return periodDays <= 3;
}

export function getXTicks(timeRange: TimeRangeType, periodDays: number, from: number, to: number, plotWidth: number) {
  const stepHours = timeRange === "3d" && plotWidth < 360 ? 12 : TICK_STEP_HOURS[timeRange];
  return isShortPeriod(periodDays)
    ? getUtcTicks(from, to, stepHours, plotWidth)
    : getTimeTicks(from, to, stepHours, plotWidth);
}

/** Range of the values with zero always inside, so the zero line is on the chart. */
export function valueBounds(values: Iterable<number | null | undefined>) {
  let min = 0;
  let max = 0;
  for (const value of values) {
    if (value == null) continue;
    min = Math.min(min, value);
    max = Math.max(max, value);
  }
  return { min, max };
}

/** Decimals the Y labels need to tell the ticks next to zero apart, at least `minDigits`. */
export function valueTickDigits(ticks: readonly number[], minDigits: number) {
  const zeroIndex = ticks.indexOf(0);
  const step = ticks[zeroIndex + 1] ?? Math.abs(ticks[zeroIndex - 1]);
  const [coefficient, exponent] = step.toExponential().split("e");
  return Math.max(minDigits, (coefficient.split(".")[1]?.length ?? 0) - Number(exponent));
}

/** Width of the Y axis for its longest label (APR spreads reach "−15 000%"). */
export function valueAxisWidth(labels: readonly string[]) {
  return Math.max(50, Math.ceil(Math.max(...labels.map((label) => label.length)) * 6.2) + 10);
}

/** "45м", "2ч", "1ч 30м": time left to the next payment. */
/**
 * Tooltip text after a leg's rate and APR: which payment the value comes from and how long it accrued,
 * "выплата 19:00 за 1ч"; "за 2ч · переход 4ч → 1ч" for a payment that bridged two schedules; "4ч" alone
 * for a payment at the cursor. `paidAt` is the formatted time of a payment before the cursor.
 */
export function paymentNote({ paidAt, interval, transition }: {
  paidAt?: string | false | null;
  interval?: number | null;
  transition?: { fromHours: number; toHours: number } | null;
}) {
  const hours = (value: number) => `${String(value).replace(".", ",")}ч`;
  const accrued = interval != null && interval > 0 ? hours(interval) : null;
  const payment = paidAt ? `выплата ${paidAt}` : null;
  if (!accrued) return payment;
  if (transition) return `${payment ? `${payment} ` : ""}за ${accrued} · переход ${hours(transition.fromHours)} → ${hours(transition.toHours)}`;
  return payment ? `${payment} за ${accrued}` : accrued;
}

export function formatDuration(ms: number) {
  const minutes = Math.max(0, Math.round(ms / MINUTE_MS));
  if (minutes < 60) return `${minutes}м`;
  const rest = minutes % 60;
  return rest ? `${Math.floor(minutes / 60)}ч ${rest}м` : `${minutes / 60}ч`;
}

/** A change of an exchange's payment interval, marked on the chart. */
export type IntervalMark = { exchange: string; ts: number; fromHours: number; toHours: number };

/** Marks at one moment; `atEdge` — announced for after the plot, drawn at its right edge. */
export type IntervalMarkGroup = { ts: number; atEdge: boolean; marks: IntervalMark[] };

/**
 * A one-off rate for a corporate event of the underlying asset (a dividend on a Binance TradFi
 * contract): not funding, so it is left out of the lines and APR and marked apart at the time axis.
 * Rate in percent; time rounded to the minute, as the payments it sits among.
 */
export type SpecialRateMark = { exchange: string; ts: number; rate: number };

/** Regular payments and the one-off special rates, which the chart and APR keep apart. */
export function splitSpecialRates<T extends { isSpecial?: boolean }>(data: readonly T[]) {
  const regular: T[] = [];
  const special: T[] = [];
  for (const item of data) (item.isSpecial ? special : regular).push(item);
  return { regular, special };
}

/** Special rates as chart marks, oldest first. */
export function specialRateMarks(data: readonly Pick<HistoricalFundingRateDto, "exchange" | "fundingTime" | "fundingRate">[]): SpecialRateMark[] {
  return data
    .map((item) => ({ exchange: item.exchange, ts: Math.round(Date.parse(item.fundingTime) / MINUTE_MS) * MINUTE_MS, rate: item.fundingRate * 100 }))
    .filter(({ ts, rate }) => Number.isFinite(ts) && Number.isFinite(rate))
    .sort((a, b) => a.ts - b.ts);
}

/** Tooltip line of a special rate: "разовая −11,57% — событие актива (дивиденд), не фандинг". */
export function specialRateNote(mark: SpecialRateMark) {
  const sign = mark.rate < 0 ? "−" : mark.rate > 0 ? "+" : "";
  return `разовая ${sign}${Math.abs(mark.rate).toFixed(2).replace(".", ",")}% — событие актива (дивиденд), не фандинг`;
}

/**
 * Marks inside the plot, those at the same minute together (Binance and Bybit often switch at
 * once). A change announced for after the plot end is kept at the edge, so it is not lost.
 */
export function groupIntervalMarks(marks: readonly IntervalMark[], from: number, end: number): IntervalMarkGroup[] {
  const groups = new Map<number, IntervalMarkGroup>();
  for (const mark of marks) {
    if (mark.ts < from) continue;
    const atEdge = mark.ts > end;
    const ts = atEdge ? end : Math.round(mark.ts / 60_000) * 60_000;
    const group = groups.get(ts) ?? { ts, atEdge, marks: [] };
    group.marks.push(mark);
    groups.set(ts, group);
  }
  return [...groups.values()].sort((a, b) => a.ts - b.ts);
}

/** One label line per distinct change; equal changes of several exchanges share a line. */
export function intervalMarkLines(group: IntervalMarkGroup) {
  const lines: { text: string; exchanges: string[] }[] = [];
  for (const { exchange, fromHours, toHours } of group.marks) {
    const text = `${fromHours}ч → ${toHours}ч`;
    const line = lines.find((item) => item.text === text);
    if (line) line.exchanges.push(exchange);
    else lines.push({ text, exchanges: [exchange] });
  }
  return lines;
}

export const INTERVAL_MARK_NEUTRAL = "var(--tg-text-secondary)";

/** Colour of a mark line: the exchange's, or neutral when several exchanges changed at that moment. */
export function intervalMarkColor(group: IntervalMarkGroup, colorOf: (exchange: string) => string) {
  const exchanges = new Set(group.marks.map(({ exchange }) => exchange));
  return exchanges.size === 1 ? colorOf(group.marks[0].exchange) : INTERVAL_MARK_NEUTRAL;
}

export const INTERVAL_LABEL_LINE_HEIGHT = 13;
/** Rough width of a label line at 11 px: enough to keep neighbours apart. */
export const intervalLabelWidth = (text: string) => text.length * 6.4;

export type IntervalLabelPlacement = {
  /** Draw the label left of its line: near the right edge, or for a change past the plot. */
  flip: boolean;
  /** Line of text the label starts on, from the top; labels that would overlap move down. */
  row: number;
};

/**
 * Places the labels of interval marks so none overlaps another: left of their line near the right
 * edge, and moved down a row while they would cover a label already placed. Groups oldest first.
 */
export function layoutIntervalLabels(groups: readonly IntervalMarkGroup[], { xOf, plotRight, textWidth, gap = 4, flipWidth = 72 }: {
  xOf: (ts: number) => number;
  plotRight: number;
  /** Width of a label line in pixels. */
  textWidth: (text: string) => number;
  gap?: number;
  flipWidth?: number;
}): IntervalLabelPlacement[] {
  const placed: { left: number; right: number; top: number; bottom: number }[] = [];
  return groups.map((group) => {
    const x = xOf(group.ts);
    const flip = group.atEdge || x > plotRight - flipWidth;
    const lines = intervalMarkLines(group);
    const width = Math.max(...lines.map(({ text }, index) => textWidth(index === 0 && group.atEdge ? `с 00:00 ${text}` : text)));
    const left = flip ? x - gap - width : x + gap;
    const right = left + width;
    let row = 0;
    while (placed.some((box) => box.left < right + gap && left < box.right + gap && box.top < row + lines.length && row < box.bottom)) row++;
    placed.push({ left, right, top: row, bottom: row + lines.length });
    return { flip, row };
  });
}
