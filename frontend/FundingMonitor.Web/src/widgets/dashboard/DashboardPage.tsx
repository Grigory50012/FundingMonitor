import { filterHistoryByExchange, filterHistoryByTimeRange } from "../../features/historical-rates/historyChartModel";
import { PercentFilter, ArbitrageActions } from "../../features/arbitrage/ArbitrageControls";
import { useMemo, useState } from "react";
import { FuturesPanel } from "../../features/arbitrage/FuturesPanel";
import { ArbitrageTable, type ArbitrageRow } from "../../features/arbitrage/ArbitrageTable";
import { CompactFilter } from "../../features/filters/CompactFilter";
import { HistoryAprSummary } from "../../features/historical-rates/HistoryAprSummary";
import { HistoryChartPanel as HistoryPanel } from "../../features/historical-rates/HistoryChartPanel";
import { Panel } from "../../shared/ui/Panel";
import { Spinner } from "../../shared/ui/Spinner";
import type { ExchangeType } from "../../types";
import { TIME_RANGES } from "../../types/history";
import { EMPTY_ARBITRAGE_FILTERS, useDashboardData } from "./useDashboardData";

export function DashboardPage() {
  const [mode, setMode] = useState<"funding" | "futures">("funding");
  const {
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
    availableCoins,
    timeRange,
    setTimeRange,
    errorMessage,
  } = useDashboardData(mode === "funding");

  function selectOpportunity(row: ArbitrageRow) {
    setMainFilters({
      symbol: row.symbol.replace(/-USDT$/, ""),
      exchanges: [row.exchangeA, row.exchangeB] as ExchangeType[],
      direction: row.shortExchange && row.longExchange
        ? { short: row.shortExchange, long: row.longExchange }
        : null,
    });
  }

  const chartHistory = useMemo(() => filterHistoryByTimeRange(
    filterHistoryByExchange(history.data, mainFilters.exchanges), timeRange,
  ), [history.data, mainFilters.exchanges, timeRange]);

  return (
    <div
      className="min-h-screen text-[var(--tg-text)]"
      style={{ backgroundColor: "var(--tg-bg)" }}
    >
      <main className="max-w-[1920px] mx-auto p-3">
        {errorMessage && (
          <div
            className="mb-6 p-4 rounded-xl"
            style={{
              backgroundColor: "rgba(229, 57, 53, 0.15)",
              border: "1px solid rgba(229, 57, 53, 0.3)",
              color: "var(--tg-negative)",
            }}
          >
            {errorMessage}
          </div>
        )}

        <Panel className="flex flex-col">
        <div className="grid lg:h-[calc(100vh-180px)] lg:min-h-[600px]">
          <section aria-labelledby="history-title" className="p-4 flex flex-col min-w-0 min-h-[420px] lg:min-h-0">
            <div className="flex min-h-8 flex-wrap items-center justify-between gap-2 mb-px">
              <div className="relative flex flex-wrap items-center gap-x-3 gap-y-2 min-w-0">
                <h3 id="history-title" className="panel-title whitespace-nowrap">
                  История ставок финансирования - {mainFilters.symbol}
                </h3>
                  <div className="flex flex-wrap items-center gap-1" role="group" aria-label="Период истории">
                    {TIME_RANGES.map((range) => (
                      <button
                        key={range.value}
                        type="button"
                        onClick={() => setTimeRange(range.value)}
                        aria-pressed={timeRange === range.value}
                        className="px-2 py-1 rounded-md text-xs font-medium whitespace-nowrap transition-all"
                        style={{
                          backgroundColor: timeRange === range.value ? "var(--tg-button)" : "var(--tg-bg-tertiary)",
                          color: timeRange === range.value ? "var(--tg-button-text)" : "var(--tg-text-secondary)",
                        }}
                      >
                        {range.label}
                      </button>
                    ))}
                  </div>
              </div>
            </div>
            <div className="mt-px h-[360px] shrink-0 overflow-hidden lg:h-auto lg:min-h-[360px] lg:flex-1">
              {history.isLoading ? (
                <div className="flex items-center justify-center h-full">
                  <div className="text-center">
                    <Spinner className="w-12 h-12 mx-auto mb-4" />
                    <p style={{ color: "var(--tg-text-secondary)" }}>
                      {"Загрузка истории..."}
                    </p>
                  </div>
                </div>
              ) : (
                <HistoryPanel
                  data={chartHistory}
                  selectedExchanges={mainFilters.exchanges}
                  direction={mainFilters.direction ?? null}
                  timeRange={timeRange}
                />
              )}
            </div>
            <HistoryAprSummary direction={mainFilters.direction ?? null} exchanges={mainFilters.exchanges} {...aprHistory} />
          </section>
        </div>
        </Panel>

        <Panel className="relative mt-3 p-6 flex flex-col h-[650px]">
          <div className="mb-3 flex gap-2" role="tablist" aria-label="Вид арбитража">
            {(["funding", "futures"] as const).map(value => (
              <button key={value} type="button" role="tab" id={"tab-" + value} aria-controls="arbitrage-results" aria-selected={mode === value}
                tabIndex={mode === value ? 0 : -1}
                onKeyDown={event => {
                  if (!["ArrowLeft", "ArrowRight", "Home", "End"].includes(event.key)) return;
                  event.preventDefault();
                  const next = event.key === "Home" ? "funding" : event.key === "End" ? "futures" : mode === "funding" ? "futures" : "funding";
                  setMode(next);
                  document.getElementById("tab-" + next)?.focus();
                }}
                className="dashboard-control aria-selected:bg-[var(--tg-button)] aria-selected:text-[var(--tg-button-text)]"
                onClick={() => setMode(value)}>
                {value === "funding" ? "Арбитраж фандинга" : "Арбитраж фьючерсов"}
              </button>
            ))}
          </div>
          <div role="tabpanel" id="arbitrage-results" aria-labelledby={"tab-" + mode} className="flex min-h-0 flex-1 flex-col">
          {mode === "futures" ? <FuturesPanel availableSymbols={availableCoins} autoRefresh={arbitrageAutoRefresh}
            setAutoRefresh={setArbitrageAutoRefresh} onSelect={selectOpportunity} /> : <>
          <div className="mb-4 flex flex-wrap items-start gap-2 text-xs">
            <div className="relative flex min-h-7 items-center gap-2">
              
              <div className="group">
                <button
                  type="button"
                  aria-label="Пояснения к таблице арбитража"
                  aria-describedby="arbitrage-table-help"
                  className="flex size-5 items-center justify-center rounded-full border border-[var(--tg-border)] text-xs font-semibold text-[var(--tg-text-secondary)] hover:text-[var(--tg-text)] focus-visible:outline focus-visible:outline-[var(--tg-button)]"
                >
                  ?
                </button>
                <div
                  id="arbitrage-table-help"
                  role="tooltip"
                  className="pointer-events-none absolute top-full left-0 z-[60] w-80 max-w-[calc(100vw-4rem)] pt-1 opacity-0 transition-opacity group-hover:pointer-events-auto group-hover:opacity-100 group-focus-within:pointer-events-auto group-focus-within:opacity-100"
                >
                  <div className="space-y-1 rounded-xl border border-[var(--tg-border)] bg-[var(--tg-bg-secondary)] p-3 panel-text leading-relaxed text-[var(--tg-text)] shadow-lg">
                    <p><strong className="text-[var(--tg-positive)]">Long</strong> — биржа для лонга.</p>
                    <p><strong className="text-[var(--tg-negative)]">Short</strong> — биржа для шорта.</p>
                    <p><strong>Спред фандинга</strong> — абсолютная разница ставок за начисление. APR учитывает частоту начислений.</p>
                    <p><strong>Спред цены</strong> — разница между bid на Short и ask на Long в процентах и долларах.</p>
                  </div>
                </div>
              </div>
            </div>
            <CompactFilter
              selectedExchanges={arbitrageFilters.exchanges}
              onExchangesChange={(exchanges) =>
                setArbitrageFilters({ ...arbitrageFilters, exchanges })
              }
              selectedSymbol={arbitrageFilters.symbol}
              onSymbolChange={(symbol) =>
                setArbitrageFilters({ ...arbitrageFilters, symbol })
              }
              availableSymbols={availableCoins}
            />
            {([
              ["minAprPercent", "Минимальный APR пары, %", "Мин. APR, %"],
              ["maxAdversePriceSpreadPercent", "Макс. неблагоприятный спред цены, %", "Макс. спред цены, %"],
            ] as const).map(([field, label, placeholder]) => (
              <PercentFilter key={field} field={field} label={label} placeholder={placeholder} compact={field === "minAprPercent"} value={arbitrageFilters[field]}
                onChange={value => setArbitrageFilters({ ...arbitrageFilters, [field]: value })} />
            ))}
            <label
              className="dashboard-control relative cursor-pointer"
              title="Только одинаковые интервалы начисления"
            >
              <input
                className="peer sr-only"
                type="checkbox"
                role="switch"
                checked={arbitrageFilters.sameFundingIntervalOnly}
                onChange={(event) => setArbitrageFilters({
                  ...arbitrageFilters,
                  sameFundingIntervalOnly: event.target.checked,
                })}
              />
              <span aria-hidden="true" className="flex h-4 w-7 shrink-0 items-center rounded-full bg-[var(--tg-hint)] p-0.5 transition-colors peer-checked:bg-[var(--tg-button)] peer-checked:[&>span]:translate-x-3">
                <span className="size-3 rounded-full bg-white transition-transform" />
              </span>
              <span>Равные интервалы</span>
            </label>
            <ArbitrageActions autoRefresh={arbitrageAutoRefresh} setAutoRefresh={setArbitrageAutoRefresh} onReset={() => setArbitrageFilters(EMPTY_ARBITRAGE_FILTERS)} />
          </div>
          <div className="flex-1 min-h-0" hidden={!arbitrageFiltersValid}>
              <ArbitrageTable
                data={arbitrage.data}
                filtersKey={arbitrage.filtersKey}
                isLoading={arbitrage.isLoading}
                onArbitrageClick={selectOpportunity}
              />
          </div>
          </>}
          </div>
        </Panel>
      </main>
    </div>
  );
}
