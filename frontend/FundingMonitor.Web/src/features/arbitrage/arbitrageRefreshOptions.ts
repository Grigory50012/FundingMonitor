/** Query options for data polled by `startDashboardRefresh` every `intervalMs`. */
export function arbitrageRefreshOptions(autoRefresh: boolean, intervalMs = 5_000) {
  return {
    staleTime: intervalMs,
    refetchInterval: false as const,
    refetchIntervalInBackground: false,
    refetchOnWindowFocus: false,
    refetchOnReconnect: false,
    retry: autoRefresh ? 2 : false as const,
    retryDelay: 2_000,
  };
}

/** The futures tab polls by itself, without the dashboard timer; errors are retried as on the funding tab. */
export function futuresRefreshOptions(autoRefresh: boolean, intervalMs = 5_000) {
  return { ...arbitrageRefreshOptions(autoRefresh, intervalMs), refetchInterval: autoRefresh ? intervalMs : false as const };
}

/** A failed refresh keeps the last loaded rows: only a load that never succeeded leaves no table. */
export function tableVisibility(query: { isError: boolean; data: unknown }) {
  return { error: query.isError, table: !query.isError || query.data !== undefined };
}
