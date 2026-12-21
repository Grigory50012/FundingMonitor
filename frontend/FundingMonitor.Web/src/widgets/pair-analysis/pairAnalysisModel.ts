import type { ExchangeType, FundingArbitrageDto, HistoricalFundingRateDto } from "../../types";
import type { HistoryAprStat } from "../../features/historical-rates/aprStats";
import type { CurrentFundingRate } from "../../features/historical-rates/historyChartData";
import type { PairLeg, PairRouteState } from "./pairRoute";

const MINUTE_MS = 60_000;

export type Direction = { short: string; long: string };

/** Live leg of the pair, from its funding row. */
export type LiveLeg = {
  exchange: string;
  symbol: string;
  url: string;
  intervalHours: number | null;
  nextFundingTime: string | null;
};

/** A change of a leg's payment interval; `announced` — the exchange reported it before any payment. */
export type IntervalChange = { ts: number; fromMinutes: number; toMinutes: number; announced: boolean };

export type HistoryLeg = {
  role: "Short" | "Long";
  exchange: string;
  url?: string;
  /** Current interval: from the live row or the opened row, else the gap between the last two payments. */
  intervalHours?: number;
  intervalChanges: IntervalChange[];
};

export type PeriodAverage = {
  /** APR spread Short − Long over the period. */
  value: number;
  /** Funding of the pair over the period, % of the position. */
  total: number;
  label: string;
  partial: boolean;
  /** Counted from the user's entry instead of a period: read «с входа», not «за …». */
  fromEntry?: boolean;
};

export function sameName(a: string | null | undefined, b: string) {
  return a?.trim().toUpperCase() === b.trim().toUpperCase();
}

/** Trade page of a coin when neither the live row nor the opened row gave one. */
export function fallbackTradeUrl(exchange: string, symbol: string) {
  const base = /^([A-Z0-9]+)-USDT$/.exec(symbol)?.[1];
  if (!base) return undefined;
  switch (exchange) {
    case "Binance": return `https://www.binance.com/en/futures/${base}USDT`;
    case "Bybit": return `https://www.bybit.com/trade/usdt/${base}USDT`;
    case "OKX": return `https://www.okx.com/en/trade-swap/${base.toLowerCase()}-usdt-swap`;
    default: return undefined;
  }
}

/** Short/Long from the live row, else from the row the pair was opened from. */
export function resolveDirection(row: Pick<FundingArbitrageDto, "shortExchange" | "longExchange"> | undefined, state: PairRouteState): Direction | null {
  if (row) return { short: row.shortExchange, long: row.longExchange };
  return state.short && state.long ? { short: state.short, long: state.long } : null;
}

/** Exchange symbols (1000PEPE-USDT) from the live row, else from the opened row. */
export function symbolsByExchange(
  row: Pick<FundingArbitrageDto, "exchangeA" | "exchangeB" | "symbolA" | "symbolB"> | undefined,
  savedLegs: readonly PairLeg[] | undefined,
): Record<string, string> {
  if (row) return { [row.exchangeA]: row.symbolA, [row.exchangeB]: row.symbolB };
  return Object.fromEntries((savedLegs ?? []).filter((leg) => leg.symbol).map((leg) => [leg.exchange, leg.symbol!]));
}

export function liveLegs(row: FundingArbitrageDto | undefined): LiveLeg[] {
  if (!row) return [];
  return [
    { exchange: row.exchangeA, symbol: row.symbolA, url: row.exchangeAUrl, intervalHours: row.fundingIntervalHoursA, nextFundingTime: row.nextFundingTimeA },
    { exchange: row.exchangeB, symbol: row.symbolB, url: row.exchangeBUrl, intervalHours: row.fundingIntervalHoursB, nextFundingTime: row.nextFundingTimeB },
  ];
}

/** Payment times of an exchange up to `now`, in whole minutes, unique, oldest first. */
export function paymentMinutes(history: readonly Pick<HistoricalFundingRateDto, "exchange" | "fundingTime">[], exchange: string, now: number) {
  return [...new Set(history
    .filter((item) => sameName(item.exchange, exchange))
    .map(({ fundingTime }) => Math.round(Date.parse(fundingTime) / MINUTE_MS))
    .filter((minute) => Number.isFinite(minute) && minute * MINUTE_MS <= now))].sort((a, b) => a - b);
}

/**
 * Interval changes since `periodStart`. A new interval counts once two gaps in a row have it,
 * so a single missing payment is not a change; the first confirmed interval is the baseline.
 */
export function intervalChanges(payments: readonly number[], periodStart: number): IntervalChange[] {
  const gaps = payments.slice(1).map((payment, index) => payment - payments[index]);
  let confirmed: number | undefined;
  const changes: IntervalChange[] = [];
  for (let index = 1; index < gaps.length; index++) {
    const minutes = gaps[index];
    if (minutes !== gaps[index - 1] || minutes === confirmed) continue;

    const ts = payments[index - 1] * MINUTE_MS;
    if (confirmed != null && ts >= periodStart) {
      changes.push({ ts, fromMinutes: confirmed, toMinutes: minutes, announced: false });
    }
    confirmed = minutes;
  }
  return changes;
}

/**
 * The last interval two gaps in a row agree on: the leg's real schedule. A one-off gap, such as a
 * missed payment or the short transitional payment when an exchange switches interval, is not one.
 */
export function confirmedInterval(payments: readonly number[]): number | undefined {
  let confirmed: number | undefined;
  for (let index = 2; index < payments.length; index++) {
    const gap = payments[index] - payments[index - 1];
    if (gap === payments[index - 1] - payments[index - 2]) confirmed = gap;
  }
  return confirmed;
}

/** Short and Long legs for the history: link, current interval and its changes over the period. */
export function buildHistoryLegs({ direction, live, saved, history, symbol, periodStart, now }: {
  direction: Direction | null;
  live: readonly LiveLeg[];
  saved: readonly PairLeg[] | undefined;
  history: readonly Pick<HistoricalFundingRateDto, "exchange" | "fundingTime">[];
  /** Coin symbol of the pair, for the fallback trade link. */
  symbol: string;
  periodStart: number;
  now: number;
}): HistoryLeg[] {
  if (!direction) return [];
  return ([
    { role: "Short", exchange: direction.short },
    { role: "Long", exchange: direction.long },
  ] as const).map((leg) => {
    const liveLeg = live.find(({ exchange }) => sameName(exchange, leg.exchange));
    const savedLeg = saved?.find(({ exchange }) => sameName(exchange, leg.exchange));
    const payments = paymentMinutes(history, leg.exchange, now);
    const lastMinutes = payments.length > 1 ? payments[payments.length - 1] - payments[payments.length - 2] : undefined;
    const tableHours = liveLeg?.intervalHours ?? savedLeg?.intervalHours;
    const currentMinutes = tableHours != null ? tableHours * 60 : lastMinutes;
    const liveMinutes = liveLeg?.intervalHours != null ? liveLeg.intervalHours * 60 : undefined;
    const nextMinute = liveLeg?.nextFundingTime ? Math.round(Date.parse(liveLeg.nextFundingTime) / MINUTE_MS) : NaN;
    const lastPayment = payments.at(-1);
    // The next payment the exchange reports is one more gap: OKX NES paid hourly until 19:00, then 23:00
    // with 03:00 next, so the 4 h interval is confirmed at 23:00 rather than at 03:00.
    const nextOnSchedule = liveMinutes != null && lastPayment != null && nextMinute - lastPayment === liveMinutes;
    const changes = intervalChanges(nextOnSchedule ? [...payments, nextMinute] : payments, periodStart);
    // The exchange already reports a new interval that no payment has shown yet.
    if (liveMinutes != null && lastMinutes != null && lastMinutes !== liveMinutes &&
      Number.isFinite(nextMinute) && nextMinute > (lastPayment ?? 0)) {
      // "From" is the schedule, not the last gap: Binance paid 19:00 → 00:00 (5 h) when moving from 8 h to 1 h.
      const fromMinutes = confirmedInterval(payments) ?? lastMinutes;
      // The mark sits where the new schedule starts, as a confirmed change does: at the last payment when the
      // next one is already on the new interval, else at the next (transitional) payment.
      if (fromMinutes !== liveMinutes) {
        changes.push({ ts: (nextOnSchedule ? lastPayment : nextMinute) * MINUTE_MS, fromMinutes, toMinutes: liveMinutes, announced: true });
      }
    }
    return {
      ...leg,
      url: liveLeg?.url || savedLeg?.url || fallbackTradeUrl(leg.exchange, savedLeg?.symbol ?? symbol),
      intervalHours: currentMinutes != null ? currentMinutes / 60 : undefined,
      intervalChanges: changes,
    };
  });
}

/** Intervals of the legs that have one, for the chart. */
export function intervalHoursByExchange(legs: readonly HistoryLeg[]): Partial<Record<ExchangeType, number>> {
  return Object.fromEntries(legs
    .filter(({ intervalHours }) => intervalHours != null)
    .map(({ exchange, intervalHours }) => [exchange, intervalHours]));
}

/**
 * Live rate per exchange. The rate of an exchange is the same in every pair, so any row of the
 * coin that contains it will do, even if the pair's direction flipped or it has no row now.
 */
export function currentRates(rows: readonly FundingArbitrageDto[], symbol: string, exchanges: readonly ExchangeType[]): CurrentFundingRate[] {
  return exchanges.flatMap((exchange) => {
    const row = rows.find((item) => sameName(item.symbol, symbol) &&
      (sameName(item.exchangeA, exchange) || sameName(item.exchangeB, exchange)));
    if (!row) return [];
    const isA = sameName(row.exchangeA, exchange);
    const nextFundingTime = Date.parse(isA ? row.nextFundingTimeA : row.nextFundingTimeB);
    return [{
      exchange,
      rate: (isA ? row.fundingRateA : row.fundingRateB) * 100,
      intervalHours: isA ? row.fundingIntervalHoursA : row.fundingIntervalHoursB,
      nextFundingTime: Number.isFinite(nextFundingTime) ? nextFundingTime : null,
    }];
  });
}

/** Spread APR and funding of the pair over the period, as in the APR table under the chart. */
export function periodAverage(stats: readonly HistoryAprStat[], periodLabel: string | undefined, direction: Direction | null): PeriodAverage | null {
  if (!direction || !periodLabel) return null;
  const short = stats.find((stat) => stat.period === periodLabel && sameName(stat.exchange, direction.short));
  const long = stats.find((stat) => stat.period === periodLabel && sameName(stat.exchange, direction.long));
  if (!short || !long) return null;
  return {
    value: short.apr - long.apr,
    total: short.totalFundingRatePercent - long.totalFundingRatePercent,
    label: periodLabel,
    partial: short.partial || long.partial,
  };
}

/** APR spread since the user's entry, annualized as the APR table does a window: sum × 365 / days. */
export function averageSince(total: number | null, entryAt: number, now: number): PeriodAverage | null {
  const days = (now - entryAt) / 86_400_000;
  if (total == null || !(days > 0)) return null;
  return { value: total * 365 / days, total, label: "с входа", partial: false, fromEntry: true };
}

/**
 * Interval changes as chart marks, in hours: those of the Short and Long legs, or, for a pair with
 * no direction now (no legs), those each exchange's own payments show.
 */
export function intervalMarks({ legs, history, exchanges, periodStart, now }: {
  legs: readonly HistoryLeg[];
  history: readonly Pick<HistoricalFundingRateDto, "exchange" | "fundingTime">[];
  exchanges: readonly string[];
  periodStart: number;
  now: number;
}) {
  const changes = legs.length > 0
    ? legs.map(({ exchange, intervalChanges }) => ({ exchange, intervalChanges }))
    : exchanges.map((exchange) => ({ exchange, intervalChanges: intervalChanges(paymentMinutes(history, exchange, now), periodStart) }));
  return changes.flatMap(({ exchange, intervalChanges: list }) => list.map(({ ts, fromMinutes, toMinutes }) => ({
    exchange, ts, fromHours: fromMinutes / 60, toHours: toMinutes / 60,
  })));
}
