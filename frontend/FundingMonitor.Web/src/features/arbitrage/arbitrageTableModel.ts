const SWAPPED_FIELDS = [
  "exchange", "exchangeUrl", "bidPrice", "askPrice", "fundingRate", "apr",
  "fundingIntervalHours", "payments", "nextFundingTime", "lastSeenOnUtc",
] as const;

function legKey(field: (typeof SWAPPED_FIELDS)[number], leg: "A" | "B") {
  return field === "exchangeUrl" ? `exchange${leg}Url` : `${field}${leg}`;
}

/**
 * Returns the row with the short leg as A, so every pair reads Short then Long
 * (as in the history panel). Rows without a direction are returned unchanged.
 */
export function orientShortFirst<T extends { exchangeA: string; exchangeB: string; shortExchange?: string | null }>(row: T): T {
  if (row.shortExchange == null || row.shortExchange !== row.exchangeB) return row;
  const result: Record<string, unknown> = { ...row };
  const source = row as Record<string, unknown>;
  for (const field of SWAPPED_FIELDS) {
    const a = legKey(field, "A");
    const b = legKey(field, "B");
    if (!(a in source) || !(b in source)) continue;
    result[a] = source[b];
    result[b] = source[a];
  }
  if (typeof source.fundingRateSpread === "number") result.fundingRateSpread = -source.fundingRateSpread;
  return result as T;
}

/** Funding earned by the pair per day, percent of position size. */
export function dailyFundingPercent(aprSpread: number | null) {
  return aprSpread == null ? null : aprSpread / 365;
}

/**
 * Effect of a funding rate on the position: positive when the position
 * receives it (short with a positive rate, long with a negative one).
 */
export function fundingEffect(rate: number, role: "short" | "long" | null) {
  if (role == null) return null;
  return role === "short" ? rate : -rate;
}

export const calcFundingRate = (rate: number): number => rate * 100;

/** "33м", "2ч 5м", "4ч"; "сейчас" once the time has come. */
export function formatTimeUntil(ms: number) {
  if (ms <= 0) return "сейчас";
  const minutes = Math.ceil(ms / 60_000);
  if (minutes < 60) return `${minutes}м`;
  const rest = minutes % 60;
  return rest ? `${Math.floor(minutes / 60)}ч ${rest}м` : `${minutes / 60}ч`;
}

type FundingLeg = { exchange: string; rate: number; payments: number; apr: number };

/**
 * Where the pair's APR comes from: the short leg receives its APR, the long leg
 * pays its APR, so the total is aprShort − aprLong (rates as fractions, APR in percent).
 */
export function aprBreakdown(short: FundingLeg, long: FundingLeg) {
  const shortEffect = short.apr;
  const longEffect = -long.apr;
  return {
    short: { ...short, effect: shortEffect, receives: shortEffect >= 0 },
    long: { ...long, effect: longEffect, receives: longEffect >= 0 },
    total: shortEffect + longEffect,
    daily: (shortEffect + longEffect) / 365,
  };
}

/** Quotes arrive every few seconds; after this long without an update a leg's spread is not trusted. */
export const STALE_AFTER_MS = 30_000;

/**
 * Age of a leg's data in milliseconds when it is stale, otherwise null
 * (also null when the time is unknown, so old API responses show no warning).
 */
export function staleAge(lastSeenOnUtc: string | null | undefined, now: number, staleAfterMs = STALE_AFTER_MS) {
  const seen = lastSeenOnUtc ? Date.parse(lastSeenOnUtc) : NaN;
  if (!Number.isFinite(seen)) return null;
  const age = now - seen;
  return age > staleAfterMs ? age : null;
}

/** "45 с", "3 мин", "2 ч". */
export function formatAge(ms: number) {
  const seconds = Math.floor(ms / 1000);
  if (seconds < 60) return `${seconds} с`;
  const minutes = Math.floor(seconds / 60);
  return minutes < 60 ? `${minutes} мин` : `${Math.floor(minutes / 60)} ч`;
}

/** "+1 пара", "+3 пары", "+5 пар". */
export function morePairsLabel(count: number) {
  const tens = count % 100;
  const ones = count % 10;
  const word = tens >= 11 && tens <= 14 ? "пар" : ones === 1 ? "пара" : ones >= 2 && ones <= 4 ? "пары" : "пар";
  return `+${count} ${word}`;
}

/** Offset of the browser's time zone at the given moment: "UTC+3", "UTC−5", "UTC". */
export function zoneLabel(at: Date) {
  const offset = -at.getTimezoneOffset();
  if (offset === 0) return "UTC";
  const hours = Math.floor(Math.abs(offset) / 60);
  const minutes = Math.abs(offset) % 60;
  return `UTC${offset > 0 ? "+" : "−"}${hours}${minutes ? `:${String(minutes).padStart(2, "0")}` : ""}`;
}

type PairKey = { symbol: string; shortExchange?: string | null; longExchange?: string | null };
type SelectedPair = { symbol: string; short: string; long: string };

/** Whether the row is the pair open in the history panel (symbol with or without -USDT, any case). */
export function isSelectedPair(row: PairKey, selected: SelectedPair | null | undefined) {
  if (!selected || !row.shortExchange || !row.longExchange) return false;
  const base = (symbol: string) => symbol.toUpperCase().replace(/-USDT$/, "");
  return base(row.symbol) === base(selected.symbol) &&
    row.shortExchange.toLowerCase() === selected.short.toLowerCase() &&
    row.longExchange.toLowerCase() === selected.long.toLowerCase();
}
