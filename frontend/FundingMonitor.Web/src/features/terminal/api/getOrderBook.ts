import { apiClient } from "../../../shared/api/client";
import type { components } from "../../../types/generated/api";

export type OrderBookDto = components["schemas"]["OrderBookDto"];

/** Order book of one exchange symbol (1000PEPE-USDT on Binance), read from the exchange on request. */
export async function getOrderBook(exchange: string, symbol: string, signal?: AbortSignal): Promise<OrderBookDto> {
  const query = new URLSearchParams({ exchange, symbol });
  const response = await apiClient.get<OrderBookDto>(`/OrderBook?${query.toString()}`, { signal });
  return response.data;
}
