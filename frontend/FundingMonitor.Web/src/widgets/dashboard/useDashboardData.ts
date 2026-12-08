import { useCallback, useEffect, useMemo, useState } from "react";
import { parseUsdAmount } from "../../shared/lib/usdAmount";
import { STORAGE_KEYS } from "../../config/storageKeys";
import { useArbitrageRates } from "../../features/arbitrage/useArbitrageRates";
import { getCurrentRates } from "../../features/current-rates/api/getCurrentRates";
import { useHistoryRates } from "../../features/historical-rates/useHistoryRates";
import { useLocalStorage } from "../../shared/hooks/useLocalStorage";
import { toUsdtSymbol } from "../../shared/lib/symbols";
import { PERIODS, type ExchangeType } from "../../types";
import type { TimeRangeType } from "../../types/history";
import { TIME_RANGES } from "../../types/history";
import { startDashboardRefresh } from "./dashboardRefresh";

const DEFAULT_COINS = ["BTC", "ETH", "SOL", "XRP", "DOGE"];


export type FilterState = {
  exchanges: ExchangeType[];
  symbol: string;
  direction?: { short: string; long: string } | null;
  /** Legs of the selected pair; symbol is the exchange's own (1000PEPE-USDT), absent in filters saved before it. */
  fundingLegs?: { exchange: string; symbol?: string; url: string; intervalHours: number | null }[];
};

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
  const history = useHistoryRates({
    symbol: toUsdtSymbol(mainFilters.symbol),
    symbolByExchange: Object.fromEntries((mainFilters.fundingLegs ?? [])
      .filter((leg) => leg.symbol)
      .map((leg) => [leg.exchange, leg.symbol!])),
    exchanges:
      mainFilters.exchanges.length > 0 ? mainFilters.exchanges : undefined,
    // The longest chart period and APR window (the APR table shows every window at once),
    // plus a day, so the payment before the window is known.
    days: Math.max(...PERIODS.map((period) => period.days)) + 1,
  });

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
  const refreshHistoryPair = Boolean(mainFilters.symbol && mainFilters.direction);
  const historyOpportunities = useArbitrageRates(
    { symbol: toUsdtSymbol(mainFilters.symbol).toUpperCase() },
    fundingActive && refreshHistoryPair,
    arbitrageAutoRefresh,
  );
  const refreshHistoryOpportunities = historyOpportunities.refresh;
  useEffect(() => startDashboardRefresh(() => {
    if (fundingActive && arbitrageAutoRefresh && !arbitragePaused && arbitrageFiltersValid) {
      void refreshArbitrage({ cancelRefetch: false });
    }
    if (fundingActive && arbitrageAutoRefresh && refreshHistoryPair) {
      void refreshHistoryOpportunities({ cancelRefetch: false });
    }
  }), [fundingActive, refreshArbitrage, arbitrageAutoRefresh, arbitragePaused, arbitrageFiltersValid, refreshHistoryPair, refreshHistoryOpportunities]);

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
    arbitrage,
    historyOpportunities: historyOpportunities.data,
    historyOpportunitiesUpdatedAt: historyOpportunities.updatedAt,
    availableCoins,
    timeRange,
    setTimeRange,
    errorMessage: history.error ?? (fundingActive ? arbitrage.error : null) ?? null,
  };
}
