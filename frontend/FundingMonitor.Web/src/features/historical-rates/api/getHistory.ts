import { apiClient } from "../../../shared/api/client";
import type { components } from "../../../types/generated/api";

type HistoricalFundingRateDto = components["schemas"]["HistoricalFundingRateDto"];

type GetHistoryParams = {
  symbol: string;
  exchanges?: string[];
  from?: string;
};

export async function getHistory(
  params: GetHistoryParams,
  signal?: AbortSignal,
): Promise<HistoricalFundingRateDto[]> {
  const queryParams = new URLSearchParams();

  queryParams.append("symbol", params.symbol);
  if (params.exchanges?.length) {
    queryParams.append("exchanges", params.exchanges.join(","));
  }
  if (params.from) queryParams.append("from", params.from);

  const response = await apiClient.get<HistoricalFundingRateDto[]>(
    `/History?${queryParams.toString()}`,
    { signal },
  );
  return Array.isArray(response.data) ? response.data : [];
}
