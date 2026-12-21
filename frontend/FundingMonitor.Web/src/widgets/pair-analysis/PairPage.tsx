import { ArbitrageTable } from "../../features/arbitrage/ArbitrageTable";
import { ErrorBanner } from "../../shared/ui/ErrorBanner";
import { Panel } from "../../shared/ui/Panel";
import { Spinner } from "../../shared/ui/Spinner";
import { TerminalPanel } from "../../features/terminal/TerminalPanel";
import { withBookPrices } from "../../features/terminal/terminalModel";
import { useOrderBooks } from "../../features/terminal/useOrderBooks";
import type { FundingArbitrageDto } from "../../types";
import { PairHistorySection } from "./PairHistorySection";
import { usePairAnalysis } from "./usePairAnalysis";

/** Analysis of one pair: its live row on top, then the funding history and APR of both legs. */
export function PairPage() {
  const {
    tab, validPair, coin, exchanges,
    panelRow, panelLoading, direction, goBack,
    pairHistory, errorMessage,
  } = usePairAnalysis();
  // Books the entry terminal loads (nothing is requested here): the row shows their best prices, so
  // the row and the terminal price the pair at one moment. Without them the row keeps the snapshot.
  const funding = tab === "funding" && panelRow && "fundingRateA" in panelRow ? panelRow as FundingArbitrageDto : null;
  const orderBooks = useOrderBooks(funding
    ? [{ exchange: funding.exchangeA, symbol: funding.symbolA }, { exchange: funding.exchangeB, symbol: funding.symbolB }]
    : [], false);
  const shownRow = funding ? withBookPrices(funding, orderBooks.books) : panelRow;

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
            <ArbitrageTable data={[shownRow!]} futures={tab === "futures"} standalone symbolHeader={backButton} />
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

        {validPair && (
          <div className="mt-1.5 flex gap-1.5 min-h-[520px] lg:min-h-0 lg:flex-1">
          <PairHistorySection coin={coin} exchanges={exchanges} direction={direction} showLegs={!panelRow} data={pairHistory} />
          {/* The terminal works with the funding row: its prices, rates and history APR. */}
          {funding && <TerminalPanel row={funding} />}
          </div>
        )}
      </main>
    </div>
  );
}
