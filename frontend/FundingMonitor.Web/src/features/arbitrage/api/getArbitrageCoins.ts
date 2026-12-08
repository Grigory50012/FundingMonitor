import { apiClient } from "../../../shared/api/client";

/** Coins that form at least one pair, under their common names (PEPE-USDT, not 1000PEPE-USDT). */
export async function getArbitrageCoins(signal?: AbortSignal): Promise<string[]> {
  const response = await apiClient.get<string[]>("/Arbitrage/coins", { signal });
  return Array.isArray(response.data) ? response.data : [];
}
