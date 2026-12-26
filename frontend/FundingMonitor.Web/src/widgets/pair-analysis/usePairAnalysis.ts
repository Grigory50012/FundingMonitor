import { useEffect, useMemo } from "react";
import { useLocation, useNavigate, useParams, useSearchParams } from "react-router";
import { coinOf } from "../../entities/coin/model";
import type { ArbitrageRow } from "../../features/arbitrage/arbitrageRowModel";
import { useArbitrageRates } from "../../features/arbitrage/useArbitrageRates";
import { useFuturesArbitrage } from "../../features/arbitrage/useFuturesArbitrage";
import type { ExchangeType } from "../../types";
import { startDashboardRefresh } from "../dashboard/dashboardRefresh";
import { useRefreshInterval } from "../../features/refresh/useRefreshInterval";
import { resolveDirection, symbolsByExchange } from "./pairAnalysisModel";
import { usePairHistory } from "./usePairHistory";
import { arbitragePath, findPairRow, parsePairParams, parseTab, readPairRouteState } from "./pairRoute";

/** Data of the pair analysis page: the pair from the address, its live row, history and chart settings. */
export function usePairAnalysis() {
  const params = useParams();
  const [searchParams] = useSearchParams();
  const location = useLocation();
  const navigate = useNavigate();
  const tab = parseTab(searchParams.get("tab"));
  const { pair, valid: validPair } = parsePairParams(params);
  const coin = coinOf(pair.symbol);
  const exchanges = useMemo(() => [pair.exchangeA, pair.exchangeB] as ExchangeType[], [pair.exchangeA, pair.exchangeB]);
  const routeState = readPairRouteState(location.state);

  // Every row of the coin, without the main table's filters: the pair stays visible even if they hide it.
  const fundingRows = useArbitrageRates({ symbol: pair.symbol }, validPair);
  const refreshFunding = fundingRows.refresh;
  const refreshIntervalMs = useRefreshInterval();
  useEffect(() => startDashboardRefresh(() => {
    if (validPair) void refreshFunding({ cancelRefetch: false });
  }, refreshIntervalMs), [validPair, refreshFunding, refreshIntervalMs]);
  const futuresRows = useFuturesArbitrage({ symbol: pair.symbol }, validPair && tab === "futures", true);
  const fundingRow = findPairRow(fundingRows.data, pair);
  const futuresRow = findPairRow(futuresRows.data ?? [], pair);
  const panelRow: ArbitrageRow | undefined = tab === "futures" ? futuresRow : fundingRow;
  const panelLoading = tab === "futures" ? futuresRows.isPending && validPair : fundingRows.isLoading;
  const direction = resolveDirection(panelRow ?? fundingRow, routeState);

  const pairHistory = usePairHistory({
    symbol: pair.symbol,
    exchanges,
    enabled: validPair,
    direction,
    liveRow: fundingRow,
    symbolByExchange: symbolsByExchange(panelRow ?? fundingRow, routeState.legs),
    savedLegs: routeState.legs,
    currentRows: fundingRows.data,
    currentUpdatedAt: fundingRows.updatedAt,
  });

  // Back to the table as it was; a pair opened by a link has no table behind it.
  const goBack = () => {
    if (location.key !== "default") navigate(-1);
    else navigate(arbitragePath(tab));
  };

  return {
    tab, validPair, coin, exchanges,
    panelRow, panelLoading, direction, goBack,
    pairHistory,
    errorMessage: pairHistory.history.error ?? (panelRow ? null : fundingRows.error),
  };
}
