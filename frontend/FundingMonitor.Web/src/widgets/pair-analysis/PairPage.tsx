import { ArbitrageTable } from "../../features/arbitrage/ArbitrageTable";
import { HistoryAprSummary } from "../../features/historical-rates/HistoryAprSummary";
import { HistoryChartPanel } from "../../features/historical-rates/HistoryChartPanel";
import { ErrorBanner } from "../../shared/ui/ErrorBanner";
import { Panel } from "../../shared/ui/Panel";
import { Spinner } from "../../shared/ui/Spinner";
import { TerminalPanel } from "../../features/terminal/TerminalPanel";
import type { FundingArbitrageDto } from "../../types";
import { HistoryLegs } from "./HistoryLegs";
import { HistoryToolbar } from "./HistoryToolbar";
import { usePairAnalysis } from "./usePairAnalysis";

/** Analysis of one pair: its live row on top, then the funding history and APR of both legs. */
export function PairPage() {
  const {
    tab, validPair, coin, exchanges,
    panelRow, panelLoading, direction, goBack,
    history, chartHistory, aprStats, historyLegs, specialRates, intervalMarks, intervalHoursByExchange, currentRates, currentUpdatedAt, average,
    timeRange, setTimeRange, chartView, setChartView,
    errorMessage,
  } = usePairAnalysis();

  const backButton = (
    <button type="button" className="dashboard-control whitespace-nowrap font-normal" onClick={goBack} title="К таблице арбитража">
      ← Арбитраж
    </button>
  );

  return (
    <div
      className="min-h-screen text-[var(--tg-text)]"
      style={{ backgroundColor: "var(--tg-bg)" }}
    >
      <main className="max-w-[1920px] mx-auto p-1.5 flex flex-col lg:h-dvh lg:min-h-[760px]">
        {errorMessage && <ErrorBanner message={errorMessage} />}

        {/* The pair panel: the live situation. The row names the coin, legs and intervals, so history has no title. */}
        <Panel className="px-3 py-2 shrink-0">
          {!panelRow && (
            <div className="mb-2 flex flex-wrap items-center gap-3">
              {backButton}
              {!validPair && <h2 className="panel-title">Пара не найдена</h2>}
            </div>
          )}
          {!validPair ? (
            <p className="panel-text text-[var(--tg-text-secondary)]">
              В адресе нет монеты или двух разных бирж из Binance, Bybit, OKX.
            </p>
          ) : panelRow ? (
            <ArbitrageTable data={[panelRow]} futures={tab === "futures"} standalone symbolHeader={backButton} />
          ) : panelLoading ? (
            <div className="flex items-center gap-3 py-3 panel-text text-[var(--tg-text-secondary)]" role="status">
              <Spinner className="h-5 w-5" /> Загрузка пары...
            </div>
          ) : (
            <p className="mb-2 panel-text text-[var(--tg-text-secondary)]">
              {coin}: сейчас у пары нет арбитража{tab === "futures" ? " по цене" : " — ставки бирж равны или у одной из бирж нет данных"}. История ниже.
            </p>
          )}
        </Panel>

        {/* History panel: its switches sit over the chart, apart from the live row they do not change. */}
        {validPair && (
          <div className="mt-1.5 flex gap-1.5 min-h-[520px] lg:min-h-0 lg:flex-1">
          <Panel className="p-3 flex flex-col min-w-0 flex-1">
            <section aria-label={`История ставок финансирования — ${coin}`} className="flex flex-col min-w-0 flex-1 min-h-0">
              <HistoryToolbar
                hasDirection={direction != null}
                view={chartView}
                onViewChange={setChartView}
                average={average}
                timeRange={timeRange}
                onTimeRangeChange={setTimeRange}
              />
              {!panelRow && historyLegs.length > 0 && <HistoryLegs legs={historyLegs} />}
              <div className="mt-px h-[360px] shrink-0 overflow-hidden lg:h-auto lg:min-h-[360px] lg:flex-1">
                {history.isLoading ? (
                  <div className="flex items-center justify-center h-full">
                    <div className="text-center">
                      <Spinner className="w-12 h-12 mx-auto mb-4" />
                      <p style={{ color: "var(--tg-text-secondary)" }}>Загрузка истории...</p>
                    </div>
                  </div>
                ) : (
                  <HistoryChartPanel
                    data={chartHistory}
                    selectedExchanges={exchanges}
                    direction={direction}
                    timeRange={timeRange}
                    intervalHoursByExchange={intervalHoursByExchange}
                    currentRates={currentRates}
                    currentUpdatedAt={currentUpdatedAt}
                    view={chartView}
                    averageSpread={average}
                    intervalMarks={intervalMarks}
                    specialRates={specialRates}
                  />
                )}
              </div>
              <HistoryAprSummary
                direction={direction}
                exchanges={exchanges}
                selectedPeriod={timeRange}
                onPeriodChange={setTimeRange}
                data={aprStats}
                isLoading={history.isLoading}
              />
            </section>
          </Panel>
          {/* The terminal works with the funding row: its prices, rates and history APR. */}
          {tab === "funding" && panelRow && "fundingRateA" in panelRow && <TerminalPanel row={panelRow as FundingArbitrageDto} />}
          </div>
        )}
      </main>
    </div>
  );
}
