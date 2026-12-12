const MINUTE_MS = 60 * 1000;
const HOUR_MS = 60 * MINUTE_MS;
const COLLECTION_DELAY_MS = MINUTE_MS;
// Longer gaps are holes in the history, not a payment interval (as in HistoricalSpreadCalculator).
const MAX_INTERVAL_MS = 8.5 * HOUR_MS;
// After this, a missing payment is not coming soon (a long outage or a delisted contract): back to hourly.
const BEHIND_LIMIT_MS = 6 * HOUR_MS;

type Payment = { exchange: string; fundingTime: string };
type HistoryQuery = { state: { data?: unknown; dataUpdatedAt: number } };

export function getNextHistoryRefreshAt(now: number): number {
  const hourStart = Math.floor(now / HOUR_MS) * HOUR_MS;
  const refreshAt = hourStart + COLLECTION_DELAY_MS;
  return refreshAt > now ? refreshAt : refreshAt + HOUR_MS;
}

/**
 * Whether an exchange should have published a newer payment by now: its last payment plus the gap
 * to the one before. The backend collects a payment within seconds, but not while the exchange is
 * unreachable, so after an outage the hourly refresh at HH:01 may come too early.
 */
export function isHistoryBehind(payments: readonly Payment[], now: number): boolean {
  const latest = new Map<string, [number, number]>();
  for (const { exchange, fundingTime } of payments) {
    const time = Date.parse(fundingTime);
    const [last = -Infinity, previous = -Infinity] = latest.get(exchange) ?? [];
    if (time > last) latest.set(exchange, [time, last]);
    else if (time > previous && time < last) latest.set(exchange, [last, time]);
  }
  for (const [last, previous] of latest.values()) {
    const interval = last - previous;
    if (!(interval > 0 && interval <= MAX_INTERVAL_MS)) continue;
    const expected = last + interval;
    if (now >= expected + COLLECTION_DELAY_MS && now < expected + BEHIND_LIMIT_MS) return true;
  }
  return false;
}

/** Hourly at HH:01; every minute while a payment is missing, until it arrives. */
export function getHistoryRefreshDelay(payments: readonly Payment[], now: number): number {
  const scheduled = getNextHistoryRefreshAt(now) - now;
  return isHistoryBehind(payments, now) ? Math.min(MINUTE_MS, scheduled) : scheduled;
}

const paymentsOf = (query: HistoryQuery) => (Array.isArray(query.state.data) ? query.state.data as Payment[] : []);

export const historyRefreshOptions = {
  staleTime: (query: HistoryQuery) =>
    getHistoryRefreshDelay(paymentsOf(query), query.state.dataUpdatedAt),
  refetchInterval: (query: HistoryQuery) => getHistoryRefreshDelay(paymentsOf(query), Date.now()),
  refetchIntervalInBackground: false,
  retry: 3,
  retryDelay: (attempt: number) => Math.min(2_000 * 2 ** attempt, 30_000),
};
