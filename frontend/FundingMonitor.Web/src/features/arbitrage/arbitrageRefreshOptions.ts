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
