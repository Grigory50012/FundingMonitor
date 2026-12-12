import { useCallback, useEffect, useMemo, useState } from "react";
import { parseUsdAmount } from "../../shared/lib/usdAmount";
import { STORAGE_KEYS } from "../../config/storageKeys";
import { useArbitrageRates } from "../../features/arbitrage/useArbitrageRates";
import { getArbitrageCoins } from "../../features/arbitrage/api/getArbitrageCoins";
import { useLocalStorage } from "../../shared/hooks/useLocalStorage";
import type { ExchangeType } from "../../types";
import { startDashboardRefresh } from "./dashboardRefresh";

const DEFAULT_COINS = ["BTC", "ETH", "SOL", "XRP", "DOGE"];


export const EMPTY_ARBITRAGE_FILTERS = {
  exchanges: [] as ExchangeType[],
  symbol: "",
  minAprPercent: "",
  maxAdversePriceSpreadPercent: "",
  minVolume24hUsd: "",
  sameFundingIntervalOnly: false,
};

export function parsePercent(value: string): number | undefined {
  const trimmed = value.trim();
  if (!/^(\d+([.,]\d*)?|[.,]\d+)$/.test(trimmed)) return undefined;
  const parsed = Number(trimmed.replace(",", "."));
  return Number.isFinite(parsed) ? parsed : undefined;
}

/** `arbitragePaused`: the user is reading the table, so its rows must not reshuffle. */
export function useDashboardData(fundingActive = true, arbitragePaused = false) {
  const [savedArbitrageFilters, setArbitrageFilters] = useLocalStorage(
    STORAGE_KEYS.arbitrageFilters,
    EMPTY_ARBITRAGE_FILTERS,
    (value) => {
      if (!value || typeof value !== "object") return false;
      const filters = value as Record<string, unknown>;
      return Array.isArray(filters.exchanges) &&
        typeof filters.symbol === "string" &&
        typeof filters.minAprPercent === "string" &&
        typeof filters.maxAdversePriceSpreadPercent === "string" &&
        typeof filters.sameFundingIntervalOnly === "boolean";
    },
  );
  // Filters saved before a filter was added lack its key: it gets the default.
  const arbitrageFilters = { ...EMPTY_ARBITRAGE_FILTERS, ...savedArbitrageFilters };
  const [arbitrageAutoRefresh, setArbitrageAutoRefresh] = useState(true);
  const minAprPercent = parsePercent(arbitrageFilters.minAprPercent);
  const maxAdversePriceSpreadPercent = parsePercent(arbitrageFilters.maxAdversePriceSpreadPercent);
  const minVolume24hUsd = parseUsdAmount(arbitrageFilters.minVolume24hUsd);
  const arbitrageFiltersValid =
    (!arbitrageFilters.minAprPercent.trim() || minAprPercent !== undefined) &&
    (!arbitrageFilters.maxAdversePriceSpreadPercent.trim() || maxAdversePriceSpreadPercent !== undefined) &&
    (!arbitrageFilters.minVolume24hUsd.trim() || minVolume24hUsd !== undefined);

  const arbitrage = useArbitrageRates({
    symbol: arbitrageFilters.symbol || undefined,
    minAprPercent,
    maxAdversePriceSpreadPercent,
    minVolume24hUsd,
    sameFundingIntervalOnly: arbitrageFilters.sameFundingIntervalOnly,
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
  }), [fundingActive, refreshArbitrage, arbitrageAutoRefresh, arbitragePaused, arbitrageFiltersValid]);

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
    arbitrageFilters,
    setArbitrageFilters,
    arbitrageFiltersValid,
    arbitrageAutoRefresh,
    setArbitrageAutoRefresh,
    arbitrage,
    availableCoins,
    errorMessage: fundingActive ? arbitrage.error : null,
  };
}
