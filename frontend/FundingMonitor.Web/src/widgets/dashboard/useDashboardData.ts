import { useCallback, useEffect, useMemo, useState } from "react";
import { STORAGE_KEYS } from "../../config/storageKeys";
import { useArbitrageRates } from "../../features/arbitrage/useArbitrageRates";
import { getCurrentRates } from "../../features/current-rates/api/getCurrentRates";
import { useHistoryRates } from "../../features/historical-rates/useHistoryRates";
import { useAprStats } from "../../features/historical-rates/useAprStats";
import { useLocalStorage } from "../../shared/hooks/useLocalStorage";
import { toUsdtSymbol } from "../../shared/lib/symbols";
import type { ExchangeType } from "../../types";
import type { TimeRangeType } from "../../types/history";
import { TIME_RANGES } from "../../types/history";
import { startDashboardRefresh } from "./dashboardRefresh";

const DEFAULT_COINS = ["BTC", "ETH", "SOL", "XRP", "DOGE"];


export type FilterState = {
  exchanges: ExchangeType[];
  symbol: string;
  direction?: { short: string; long: string } | null;
  fundingLegs?: { exchange: string; url: string; intervalHours: number | null }[];
};

export const EMPTY_ARBITRAGE_FILTERS = {
  exchanges: [] as ExchangeType[],
  symbol: "",
  minAprPercent: "",
  maxAdversePriceSpreadPercent: "",
  sameFundingIntervalOnly: false,
};

export function parsePercent(value: string): number | undefined {
  const trimmed = value.trim();
  if (!/^(\d+([.,]\d*)?|[.,]\d+)$/.test(trimmed)) return undefined;
  const parsed = Number(trimmed.replace(",", "."));
  return Number.isFinite(parsed) ? parsed : undefined;
}

export function useDashboardData(fundingActive = true) {
  const [savedFilters, setMainFilters] = useLocalStorage<FilterState>(
    STORAGE_KEYS.mainFilters,
    {
      exchanges: ["Binance", "Bybit"],
      symbol: "BTC",
    },
  );
  const mainFilters: FilterState = savedFilters.exchanges.length === 2 ? savedFilters : {
    ...savedFilters, exchanges: ["Binance", "Bybit"],
  };
  const [arbitrageFilters, setArbitrageFilters] = useLocalStorage(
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
  const [arbitrageAutoRefresh, setArbitrageAutoRefresh] = useState(true);
  const history = useHistoryRates({
    symbol: toUsdtSymbol(mainFilters.symbol),
    exchanges:
      mainFilters.exchanges.length > 0 ? mainFilters.exchanges : undefined,
    limit: 1000,
  });

  const aprHistory = useAprStats({
    symbol: mainFilters.symbol,
    selectedExchanges: mainFilters.exchanges,
  });
  const minAprPercent = parsePercent(arbitrageFilters.minAprPercent);
  const maxAdversePriceSpreadPercent = parsePercent(arbitrageFilters.maxAdversePriceSpreadPercent);
  const arbitrageFiltersValid =
    (!arbitrageFilters.minAprPercent.trim() || minAprPercent !== undefined) &&
    (!arbitrageFilters.maxAdversePriceSpreadPercent.trim() || maxAdversePriceSpreadPercent !== undefined);

  const arbitrage = useArbitrageRates({
    symbol: arbitrageFilters.symbol || undefined,
    minAprPercent,
    maxAdversePriceSpreadPercent,
    sameFundingIntervalOnly: arbitrageFilters.sameFundingIntervalOnly,
    exchanges:
      arbitrageFilters.exchanges.length > 0
        ? arbitrageFilters.exchanges
        : undefined,
  }, fundingActive && arbitrageFiltersValid, arbitrageAutoRefresh);

  const refreshArbitrage = arbitrage.refresh;
  const refreshHistoryPair = Boolean(mainFilters.symbol && mainFilters.direction);
  const historyOpportunities = useArbitrageRates(
    { symbol: toUsdtSymbol(mainFilters.symbol).toUpperCase() },
    fundingActive && refreshHistoryPair,
    arbitrageAutoRefresh,
  );
  const refreshHistoryOpportunities = historyOpportunities.refresh;
  useEffect(() => startDashboardRefresh(() => {
    if (fundingActive && arbitrageAutoRefresh && arbitrageFiltersValid) {
      void refreshArbitrage({ cancelRefetch: false });
    }
    if (fundingActive && arbitrageAutoRefresh && refreshHistoryPair) {
      void refreshHistoryOpportunities({ cancelRefetch: false });
    }
  }), [fundingActive, refreshArbitrage, arbitrageAutoRefresh, arbitrageFiltersValid, refreshHistoryPair, refreshHistoryOpportunities]);

  const [allCoins, setAllCoins] = useState<string[]>([]);
  const [timeRange, setTimeRange] = useLocalStorage<TimeRangeType>(
    STORAGE_KEYS.timeRange,
    "1d",
    (value) => TIME_RANGES.some((range) => range.value === value),
  );

  const loadAllCoins = useCallback(async () => {
    try {
      const data = await getCurrentRates({});
      const coins = Array.from(
        new Set(data.map((item) => item.symbol.replace("-USDT", ""))),
      ).sort();
      setAllCoins(coins);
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
    mainFilters,
    setMainFilters,
    arbitrageFilters,
    setArbitrageFilters,
    arbitrageFiltersValid,
    arbitrageAutoRefresh,
    setArbitrageAutoRefresh,
    history,
    aprHistory,
    arbitrage,
    historyOpportunities: historyOpportunities.data,
    availableCoins,
    timeRange,
    setTimeRange,
    errorMessage: history.error ?? (fundingActive ? arbitrage.error : null) ?? null,
  };
}
