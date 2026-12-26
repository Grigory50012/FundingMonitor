import { RefreshControl } from "../../features/arbitrage/RefreshControl";
import { SegmentedControl } from "../../shared/ui/SegmentedControl";
import { MainSwitch } from "./MainSwitch";
import { useState } from "react";
import { useNavigate, useSearchParams } from "react-router";
import { FuturesPanel } from "../../features/arbitrage/FuturesPanel";
import { FavoritesToggle } from "../../features/arbitrage/FavoritesToggle";
import { HiddenCoinsMenu } from "../../features/arbitrage/HiddenCoinsMenu";
import { useVisibleRows } from "../../features/arbitrage/useCoinLists";
import { ArbitrageLegend } from "../../features/arbitrage/ArbitrageLegend";
import { ArbitrageTable } from "../../features/arbitrage/ArbitrageTable";
import type { ArbitrageRow } from "../../features/arbitrage/arbitrageRowModel";
import { FilterBar } from "../../features/filters/FilterBar";
import { Panel } from "../../shared/ui/Panel";
import { ErrorBanner } from "../../shared/ui/ErrorBanner";
import { readSession, writeSession } from "../../shared/lib/sessionStore";
import { STORAGE_KEYS } from "../../config/storageKeys";
import { pairPath, parseTab, type PairRouteState, type PairTab } from "../pair-analysis/pairRoute";
import { EMPTY_ARBITRAGE_FILTERS, FUNDING_NUMERIC_FILTERS, useDashboardData } from "./useDashboardData";

type LastPair = { symbol: string; short: string; long: string };

function readLastPair(): LastPair | null {
  try {
    const value: unknown = JSON.parse(readSession(STORAGE_KEYS.lastPair) ?? "null");
    if (!value || typeof value !== "object") return null;
    const pair = value as Record<string, unknown>;
    return typeof pair.symbol === "string" && typeof pair.short === "string" && typeof pair.long === "string"
      ? { symbol: pair.symbol, short: pair.short, long: pair.long } : null;
  } catch {
    return null;
  }
}

/** Main page: the arbitrage table; a row opens the pair analysis page. */
export function DashboardPage() {
  const [searchParams, setSearchParams] = useSearchParams();
  const mode = parseTab(searchParams.get("tab"));
  const setMode = (tab: PairTab) => setSearchParams(tab === "futures" ? { tab } : {}, { replace: true });
  const navigate = useNavigate();
  const [tableHovered, setTableHovered] = useState(false);
  const [futuresUpdatedAt, setFuturesUpdatedAt] = useState(0);
  const {
    fundingFilters,
    arbitrageAutoRefresh,
    setArbitrageAutoRefresh,
    arbitrage,
    availableCoins,
    errorMessage,
  } = useDashboardData(mode === "funding", tableHovered);
  const [lastPair] = useState(readLastPair);
  const { favoritesOnly } = fundingFilters.filters;
  const fundingRows = useVisibleRows(arbitrage.data, favoritesOnly);

  function openPair(row: ArbitrageRow) {
    const state: PairRouteState = {
      short: row.shortExchange,
      long: row.longExchange,
      legs: [
        { exchange: row.exchangeA, symbol: row.symbolA, url: row.exchangeAUrl, intervalHours: "fundingIntervalHoursA" in row ? row.fundingIntervalHoursA : null },
        { exchange: row.exchangeB, symbol: row.symbolB, url: row.exchangeBUrl, intervalHours: "fundingIntervalHoursB" in row ? row.fundingIntervalHoursB : null },
      ],
    };
    writeSession(STORAGE_KEYS.lastPair, JSON.stringify({ symbol: row.symbol, short: row.shortExchange, long: row.longExchange }));
    navigate(pairPath(row, mode), { state });
  }

  return (
    <div
      className="min-h-screen text-[var(--tg-text)]"
      style={{ backgroundColor: "var(--tg-bg)" }}
    >
      <main className="max-w-[1920px] mx-auto p-1.5">
        {errorMessage && <ErrorBanner message={errorMessage} />}

        {/* Fits the screen, so the table scrolls inside a fully visible panel instead of competing with the page scroll. */}
        <Panel className="relative p-3 flex flex-col h-[clamp(480px,calc(100dvh-0.75rem),1400px)]">
          <div className="mb-3 flex flex-wrap items-center justify-between gap-3">
            <div className="flex items-center gap-3">
              <h1 className="sr-only">Арбитраж</h1>
              <MainSwitch value="arbitrage" />
              <SegmentedControl
                ariaLabel="Вид арбитража"
                value={mode}
                onChange={setMode}
                tabs={{ idPrefix: "tab", controls: "arbitrage-results" }}
                options={[{ value: "funding", label: "Фандинг" }, { value: "futures", label: "Фьючерсы" }]}
              />
            </div>
            <div className="flex items-center gap-3">
              <RefreshControl
                updatedAt={mode === "funding" ? arbitrage.updatedAt : futuresUpdatedAt}
                autoRefresh={arbitrageAutoRefresh}
                setAutoRefresh={setArbitrageAutoRefresh}
                paused={tableHovered}
              />
              {/* The legend describes the funding table. */}
              {mode === "funding" && <ArbitrageLegend />}
            </div>
          </div>
          <div role="tabpanel" id="arbitrage-results" aria-labelledby={"tab-" + mode} className="flex min-h-0 flex-1 flex-col">
          {mode === "futures" ? <FuturesPanel availableSymbols={availableCoins} autoRefresh={arbitrageAutoRefresh && !tableHovered}
            onSelect={openPair} selected={lastPair} onUpdatedAt={setFuturesUpdatedAt} onHoverChange={setTableHovered} /> : <>
          <FilterBar filters={fundingFilters.filters} defaults={EMPTY_ARBITRAGE_FILTERS} numeric={FUNDING_NUMERIC_FILTERS}
            update={fundingFilters.update} reset={fundingFilters.reset} availableSymbols={availableCoins}
            afterAssetType={<>
              <FavoritesToggle value={favoritesOnly} onChange={(value) => fundingFilters.update("favoritesOnly", value)} />
              <HiddenCoinsMenu />
            </>}>
            <button
              type="button"
              className="dashboard-control"
              aria-pressed={fundingFilters.filters.sameFundingIntervalOnly}
              title="Только пары с одинаковыми интервалами выплат"
              onClick={() => fundingFilters.update("sameFundingIntervalOnly", !fundingFilters.filters.sameFundingIntervalOnly)}
            >
              = Равные интервалы
            </button>
          </FilterBar>
          <div className="flex-1 min-h-0" hidden={!fundingFilters.valid}
            onMouseEnter={() => setTableHovered(true)} onMouseLeave={() => setTableHovered(false)}>
              <ArbitrageTable
                data={fundingRows}
                filtersKey={`${arbitrage.filtersKey}|${favoritesOnly}`}
                emptyMessage={favoritesOnly ? "Нет возможностей по избранным монетам" : undefined}
                isLoading={arbitrage.isLoading}
                onArbitrageClick={openPair}
                selected={lastPair}
              />
          </div>
          </>}
          </div>
        </Panel>
      </main>
    </div>
  );
}
