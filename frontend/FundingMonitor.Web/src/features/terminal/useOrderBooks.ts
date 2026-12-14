import { useQueries } from "@tanstack/react-query";
import type { OrderBook } from "./terminalModel";
import { getOrderBook } from "./api/getOrderBook";

/** Refresh period of the books while the terminal is open. */
const REFRESH_MS = 2000;

/**
 * Order books of the pair's legs, every 2 s, only while `enabled` (the terminal is open) and the
 * browser tab is visible: nothing is requested on other pages or in a hidden tab.
 */
export function useOrderBooks(legs: { exchange: string; symbol: string }[], enabled: boolean) {
  const queries = useQueries({
    queries: legs.map(({ exchange, symbol }) => ({
      queryKey: ["order-book", exchange, symbol],
      queryFn: ({ signal }: { signal: AbortSignal }) => getOrderBook(exchange, symbol, signal),
      enabled,
      refetchInterval: REFRESH_MS,
      refetchIntervalInBackground: false,
      staleTime: REFRESH_MS,
      retry: false,
      // A book older than a refresh misleads more than none: drop it once the leg stops refreshing.
      gcTime: REFRESH_MS * 5,
    })),
  });

  const books: Partial<Record<string, OrderBook>> = {};
  const failed: string[] = [];
  legs.forEach(({ exchange }, index) => {
    const query = queries[index];
    if (query.data && !query.isError) books[exchange] = { bids: query.data.bids, asks: query.data.asks };
    else if (query.isError) failed.push(exchange);
  });
  return { books, failed, loading: queries.some((query) => query.isPending && enabled) };
}
