const SWAPPED_FIELDS = [
  "exchange", "exchangeUrl", "bidPrice", "askPrice", "fundingRate", "apr",
  "fundingIntervalHours", "payments", "nextFundingTime",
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
