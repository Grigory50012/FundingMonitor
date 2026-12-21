import { useQuery } from "@tanstack/react-query";
import type { OrderBook } from "./terminalModel";
import { getOrderBook } from "./api/getOrderBook";

/** Refresh period of the books while the terminal is open. */
const REFRESH_MS = 2000;
/** A book older than this is left out: a page reading the cache falls back to the quotes snapshot. */
const MAX_AGE_MS = 6000;

type Leg = { exchange: string; symbol: string };
type PairBooks = { books: Partial<Record<string, OrderBook>>; failed: string[] };

/** Both legs are read in parallel and land together, so a spread is never priced on one new and one old book. */
async function loadBooks(legs: readonly Leg[], signal: AbortSignal): Promise<PairBooks> {
  const results = await Promise.allSettled(legs.map(({ exchange, symbol }) => getOrderBook(exchange, symbol, signal)));
  const books: Partial<Record<string, OrderBook>> = {};
  const failed: string[] = [];
  results.forEach((result, index) => {
    const { exchange } = legs[index];
    if (result.status === "fulfilled") books[exchange] = { bids: result.value.bids, asks: result.value.asks };
    else failed.push(exchange);
  });
  if (signal.aborted) throw signal.reason;
  return { books, failed };
}

/**
 * Order books of the pair's legs, every 2 s, only while `enabled` (the terminal is open) and the
 * browser tab is visible: nothing is requested on other pages or in a hidden tab. With `enabled`
 * false it only reads what the terminal has loaded. Both legs update at once; only fresh books are returned.
 */
export function useOrderBooks(legs: readonly Leg[], enabled: boolean) {
  // One key for the pair whatever the order of its legs, so the terminal and its page share the cache.
  const sorted = [...legs].sort((a, b) => a.exchange.localeCompare(b.exchange));
  const query = useQuery({
    queryKey: ["order-books", sorted.map(({ exchange, symbol }) => `${exchange}:${symbol}`)],
    queryFn: ({ signal }) => loadBooks(sorted, signal),
    enabled: enabled && sorted.length > 0,
    refetchInterval: REFRESH_MS,
    refetchIntervalInBackground: false,
    staleTime: REFRESH_MS,
    retry: false,
    // A book older than a refresh misleads more than none: drop it once the pair stops refreshing.
    gcTime: REFRESH_MS * 5,
  });

  const fresh = query.data && Date.now() - query.dataUpdatedAt <= MAX_AGE_MS;
  return {
    books: fresh ? query.data!.books : {},
    failed: query.data?.failed ?? [],
    loading: query.isPending && enabled,
  };
}
