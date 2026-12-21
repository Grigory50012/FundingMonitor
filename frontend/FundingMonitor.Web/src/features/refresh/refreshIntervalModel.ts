/**
 * How often live pages poll the API. The backend refreshes quotes every 3 s
 * (`UpdateIntervalSeconds`), so polling faster would only repeat the same snapshot.
 */
export const REFRESH_INTERVALS_MS = [3_000, 5_000, 10_000, 30_000] as const;
export type RefreshIntervalMs = (typeof REFRESH_INTERVALS_MS)[number];
export const DEFAULT_REFRESH_INTERVAL_MS: RefreshIntervalMs = 5_000;

export function isRefreshInterval(value: unknown): value is RefreshIntervalMs {
  return REFRESH_INTERVALS_MS.includes(value as RefreshIntervalMs);
}

/** A saved value, or the default when it is missing, unreadable or no longer offered. */
export function parseRefreshInterval(raw: string | null): RefreshIntervalMs {
  if (raw == null) return DEFAULT_REFRESH_INTERVAL_MS;
  try {
    const value: unknown = JSON.parse(raw);
    return isRefreshInterval(value) ? value : DEFAULT_REFRESH_INTERVAL_MS;
  } catch {
    return DEFAULT_REFRESH_INTERVAL_MS;
  }
}
