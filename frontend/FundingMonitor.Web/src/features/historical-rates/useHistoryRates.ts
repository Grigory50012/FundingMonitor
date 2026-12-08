import { useQuery, useQueryClient } from "@tanstack/react-query";
import { getApiErrorMessage } from "../../shared/api/apiErrorModel";
import type { ExchangeType, HistoricalFundingRateDto } from "../../types";
import { getHistory } from "./api/getHistory";
import { historySince, loadHistoryPerExchange, requestSymbol } from "./historyRequests";
import { historyRefreshOptions } from "./historyRefreshSchedule";

type HistoryParams = {
  symbol: string;
  /** Exchange symbol where it differs from `symbol`: Binance lists PEPE as 1000PEPE-USDT. */
  symbolByExchange?: Partial<Record<string, string>>;
  exchanges?: ExchangeType[];
  /** How many days back to load; the window moves with every refresh, the cache key stays. */
  days: number;
};

const EMPTY_HISTORY: HistoricalFundingRateDto[] = [];

export function useHistoryRates(params?: HistoryParams) {
  const queryClient = useQueryClient();
  const { symbol = "", days = 0 } = params ?? {};
  const exchanges = [...(params?.exchanges ?? [])].sort();
  const symbols = Object.fromEntries(exchanges.flatMap((exchange) => {
    const own = params?.symbolByExchange?.[exchange];
    return own && own !== symbol ? [[exchange, own]] : [];
  }));
  const query = useQuery({
    queryKey: ["historical-rates", symbol, "history", { exchanges, symbols, days }],
    queryFn: ({ signal }) => loadHistoryPerExchange(
      exchanges.length ? exchanges : undefined,
      (requestExchanges) => getHistory({
        symbol: requestSymbol(symbol, symbols, requestExchanges),
        exchanges: requestExchanges, from: historySince(Date.now(), days),
      }, signal),
    ),
    enabled: Boolean(symbol),
    ...historyRefreshOptions,
  });

  return {
    data: (query.data as HistoricalFundingRateDto[] | undefined) ?? EMPTY_HISTORY,
    isLoading: query.isLoading,
    error: query.error
      ? getApiErrorMessage(query.error, "Не удалось загрузить исторические данные")
      : null,
    refresh: () => queryClient.invalidateQueries({ queryKey: ["historical-rates", symbol] }),
  };
}
