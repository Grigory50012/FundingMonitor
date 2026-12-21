import { HistoryAprSummary } from "../../features/historical-rates/HistoryAprSummary";
import { HistoryChartPanel } from "../../features/historical-rates/HistoryChartPanel";
import { Panel } from "../../shared/ui/Panel";
import { Spinner } from "../../shared/ui/Spinner";
import type { ExchangeType } from "../../types";
import { HistoryLegs } from "./HistoryLegs";
import { HistoryToolbar } from "./HistoryToolbar";
import type { Direction } from "./pairAnalysisModel";
import type { PairHistory } from "./usePairHistory";

/**
 * History of the pair: chart switches, the chart and the APR table. Its switches sit over the chart,
 * apart from the live row they do not change.
 */
export function PairHistorySection({ coin, exchanges, direction, showLegs, data }: {
  coin: string;
  exchanges: ExchangeType[];
  direction: Direction | null;
  /** Name the legs above the chart: without a live row nothing else names them. */
  showLegs: boolean;
  data: PairHistory;
}) {
  const { history, chartHistory, aprStats, historyLegs, specialRates, intervalMarks, intervalHoursByExchange,
    currentRates, currentUpdatedAt, average, timeRange, setTimeRange, chartView, setChartView, entryAt, sinceEntry,
    canFromEntry, fromEntry, setFromEntry } = data;
  return (
    <Panel className="p-3 flex flex-col min-w-0 flex-1">
      <section aria-label={`История ставок финансирования — ${coin}`} className="flex flex-col min-w-0 flex-1 min-h-0">
        <HistoryToolbar
          hasDirection={direction != null}
          view={chartView}
          onViewChange={setChartView}
          average={average}
          sinceEntry={sinceEntry}
          fromEntry={canFromEntry ? { on: fromEntry, onChange: setFromEntry } : null}
          timeRange={timeRange}
          onTimeRangeChange={setTimeRange}
        />
        {showLegs && historyLegs.length > 0 && <HistoryLegs legs={historyLegs} />}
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
              entryAt={entryAt}
              rangeStart={fromEntry ? entryAt : null}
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
  );
}
