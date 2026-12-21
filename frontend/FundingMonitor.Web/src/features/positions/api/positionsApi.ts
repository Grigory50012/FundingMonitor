import { apiClient } from "../../../shared/api/client";
import type { FundingArbitrageDto } from "../../../types";
import type { PositionDto, SavePositionRequest } from "../positionsModel";

export type PairSides = { symbol: string; shortExchange: string; longExchange: string; shortSymbol?: string; longSymbol?: string };

/**
 * The pair with the given sides, whatever the rates and prices do; null when it is not quoted now.
 * Leg symbols pick the legs when an exchange lists the coin under several symbols.
 */
export async function getFundingPair(sides: PairSides, signal?: AbortSignal): Promise<FundingArbitrageDto | null> {
  const params = new URLSearchParams({ symbol: sides.symbol, shortExchange: sides.shortExchange, longExchange: sides.longExchange });
  if (sides.shortSymbol) params.set("shortSymbol", sides.shortSymbol);
  if (sides.longSymbol) params.set("longSymbol", sides.longSymbol);
  const response = await apiClient.get<FundingArbitrageDto>(`/Arbitrage/funding/pair?${params}`, {
    signal,
    validateStatus: (status) => status === 200 || status === 404,
  });
  return response.status === 404 ? null : response.data;
}

export async function getPositions(status: "open" | "closed", signal?: AbortSignal): Promise<PositionDto[]> {
  const response = await apiClient.get<PositionDto[]>(`/Positions?status=${status}`, { signal });
  return Array.isArray(response.data) ? response.data : [];
}

/** The position, or null when it was deleted. */
export async function getPosition(id: string, signal?: AbortSignal): Promise<PositionDto | null> {
  const response = await apiClient.get<PositionDto>(`/Positions/${encodeURIComponent(id)}`, {
    signal,
    validateStatus: (status) => status === 200 || status === 404,
  });
  return response.status === 404 ? null : response.data;
}

export async function createPosition(request: SavePositionRequest): Promise<PositionDto> {
  return (await apiClient.post<PositionDto>("/Positions", request)).data;
}

export async function updatePosition(id: string, request: SavePositionRequest): Promise<PositionDto> {
  return (await apiClient.put<PositionDto>(`/Positions/${encodeURIComponent(id)}`, request)).data;
}

export async function closePosition(id: string): Promise<PositionDto> {
  return (await apiClient.post<PositionDto>(`/Positions/${encodeURIComponent(id)}/close`)).data;
}

export async function deletePosition(id: string): Promise<void> {
  await apiClient.delete(`/Positions/${encodeURIComponent(id)}`);
}
