import { useCallback, useEffect, useMemo, useState } from "react";
import { STORAGE_KEYS } from "../../config/storageKeys";
import { useArbitrageRates } from "../../features/arbitrage/useArbitrageRates";
import { getArbitrageCoins } from "../../features/arbitrage/api/getArbitrageCoins";
import { assetTypeParam, toAssetFilter, type NumericFilterSpec } from "../../features/filters/filtersModel";
import { usePersistedFilters } from "../../features/filters/usePersistedFilters";
import type { ExchangeType } from "../../types";
import { startDashboardRefresh } from "./dashboardRefresh";
import { useRefreshInterval } from "../../features/refresh/useRefreshInterval";

const DEFAULT_COINS = ["BTC", "ETH", "SOL", "XRP", "DOGE"];

export const EMPTY_ARBITRAGE_FILTERS = {
  exchanges: [] as ExchangeType[],
  symbol: "",
  minAprPercent: "",
  maxAdversePriceSpreadPercent: "",
  minVolume24hUsd: "",
  sameFundingIntervalOnly: false,
  assetType: "all" as string,
  favoritesOnly: false,
};

type NumericKey = "minAprPercent" | "maxAdversePriceSpreadPercent" | "minVolume24hUsd";
export const FUNDING_NUMERIC_FILTERS: NumericFilterSpec<NumericKey>[] = [
  { key: "minAprPercent", id: "minAprPercent", unit: "%", label: "Минимальный APR пары, %", prefix: "APR от" },
  { key: "maxAdversePriceSpreadPercent", id: "maxAdversePriceSpreadPercent", unit: "%",
    label: "Максимальный неблагоприятный спред цены, %", prefix: "Потеря на цене до" },
  { key: "minVolume24hUsd", id: "minVolume24hUsd", unit: "$",
    label: "Минимальный объём торгов за 24 ч на каждой из двух бирж, $ (например 500K или 1M)", prefix: "Объём от" },
];

/** `arbitragePaused`: the user is reading the table, so its rows must not reshuffle. */
export function useDashboardData(fundingActive = true, arbitragePaused = false) {
  const fundingFilters = usePersistedFilters(STORAGE_KEYS.arbitrageFilters, EMPTY_ARBITRAGE_FILTERS, FUNDING_NUMERIC_FILTERS);
  const { filters: arbitrageFilters, values, valid: arbitrageFiltersValid } = fundingFilters;
  const [arbitrageAutoRefresh, setArbitrageAutoRefresh] = useState(true);
  const refreshIntervalMs = useRefreshInterval();

  const arbitrage = useArbitrageRates({
    symbol: arbitrageFilters.symbol || undefined,
    minAprPercent: values.minAprPercent,
    maxAdversePriceSpreadPercent: values.maxAdversePriceSpreadPercent,
    minVolume24hUsd: values.minVolume24hUsd,
    sameFundingIntervalOnly: arbitrageFilters.sameFundingIntervalOnly,
    assetType: assetTypeParam(toAssetFilter(arbitrageFilters.assetType)),
    exchanges:
      arbitrageFilters.exchanges.length > 0
        ? arbitrageFilters.exchanges
        : undefined,
  }, fundingActive && arbitrageFiltersValid, arbitrageAutoRefresh);

  const refreshArbitrage = arbitrage.refresh;
  useEffect(() => startDashboardRefresh(() => {
    if (fundingActive && arbitrageAutoRefresh && !arbitragePaused && arbitrageFiltersValid) {
      void refreshArbitrage({ cancelRefetch: false });
    }
  }, refreshIntervalMs), [fundingActive, refreshArbitrage, arbitrageAutoRefresh, arbitragePaused, arbitrageFiltersValid, refreshIntervalMs]);

  const [allCoins, setAllCoins] = useState<string[]>([]);
  const loadAllCoins = useCallback(async () => {
    try {
      const data = await getArbitrageCoins();
      setAllCoins(data.map((symbol) => symbol.replace("-USDT", "")));
    } catch (err) {
      console.error("Failed to load all coins:", err);
    }
  }, []);

  useEffect(() => {
    loadAllCoins();
  }, [loadAllCoins]);

  const availableCoins = useMemo(
    () => Array.from(new Set([...DEFAULT_COINS, ...allCoins])).sort(),
    [allCoins],
  );

  return {
    fundingFilters,
    arbitrageAutoRefresh,
    setArbitrageAutoRefresh,
    arbitrage,
    availableCoins,
    errorMessage: fundingActive ? arbitrage.error : null,
  };
}
