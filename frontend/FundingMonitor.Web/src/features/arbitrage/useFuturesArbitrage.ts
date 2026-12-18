import { useQuery } from "@tanstack/react-query";
import { apiClient } from "../../shared/api/client";
import type { components } from "../../types/generated/api";

type Row = components["schemas"]["FuturesArbitrageDto"];
type FuturesParams = { symbol?: string; exchanges?: string; minPriceSpreadPercent?: number; maxAdverseAprPercent?: number; minVolume24hUsd?: number; assetType?: string };

/** Futures arbitrage rows; refetched every 5 s while `autoRefresh`. */
export function useFuturesArbitrage(params: FuturesParams, enabled: boolean, autoRefresh: boolean) {
  return useQuery({ queryKey: ["arbitrage", "futures", params], enabled,
    queryFn: async ({ signal }) => (await apiClient.get<Row[]>("/Arbitrage/futures", { params, signal })).data,
    refetchInterval: autoRefresh ? 5000 : false, refetchOnWindowFocus: false });
}
