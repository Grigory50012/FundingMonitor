/**
 * History is requested per exchange: each exchange may list the coin under its own symbol
 * (see `requestSymbol`), and a failed exchange fails the whole load, so the chart never
 * shows one leg without the other.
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

/**
 * Symbol of one history request. An exchange may list the coin under its own symbol
 * (Binance 1000PEPE-USDT for PEPE-USDT); it applies only to a request for that exchange alone.
 */
export function requestSymbol(
  symbol: string,
  symbolByExchange: Partial<Record<string, string>> | undefined,
  exchanges: readonly string[] | undefined,
): string {
  return exchanges?.length === 1 ? symbolByExchange?.[exchanges[0]] ?? symbol : symbol;
}

/** Start of the history window: the chart and the APR table cover at most `days` days back from `now`. */
export function historySince(now: number, days: number): string {
  return new Date(now - days * 86_400_000).toISOString();
}
