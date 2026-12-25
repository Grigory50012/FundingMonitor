import { useQuery } from "@tanstack/react-query";
import { apiClient } from "../../shared/api/client";
import { futuresRefreshOptions } from "./arbitrageRefreshOptions";
import { useRefreshInterval } from "../refresh/useRefreshInterval";
import type { components } from "../../types/generated/api";

type Row = components["schemas"]["FuturesArbitrageDto"];
type FuturesParams = { symbol?: string; exchanges?: string; minPriceSpreadPercent?: number; maxAdverseAprPercent?: number; minVolume24hUsd?: number; assetType?: string };

/** Futures arbitrage rows; refetched at the chosen auto-refresh interval while `autoRefresh`. */
export function useFuturesArbitrage(params: FuturesParams, enabled: boolean, autoRefresh: boolean) {
  const intervalMs = useRefreshInterval();
  return useQuery({ queryKey: ["arbitrage", "futures", params], enabled,
    queryFn: async ({ signal }) => (await apiClient.get<Row[]>("/Arbitrage/futures", { params, signal })).data,
    ...futuresRefreshOptions(autoRefresh, intervalMs) });
}
