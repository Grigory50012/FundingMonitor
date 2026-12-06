/**
 * The history API returns the newest `limit` rows across all requested
 * exchanges combined. Two hourly exchanges produce 48 rows a day, so a single
 * 1000-row request covers only ~20.8 days and cuts the 21- and 30-day charts.
 * Requesting each exchange separately gives every exchange its own limit
 * (1000 hourly payments ≈ 41 days).
 */
export async function loadHistoryPerExchange<T>(
  exchanges: readonly string[] | undefined,
  load: (exchanges: string[] | undefined) => Promise<T[]>,
): Promise<T[]> {
  if (!exchanges || exchanges.length <= 1) {
    return load(exchanges ? [...exchanges] : undefined);
  }
  const parts = await Promise.all(exchanges.map((exchange) => load([exchange])));
  return parts.flat();
}
