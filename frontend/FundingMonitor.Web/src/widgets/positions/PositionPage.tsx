import { useEffect, useMemo } from "react";
import { useLocation, useNavigate, useParams } from "react-router";
import { ExitTerminal } from "../../features/positions/ExitTerminal";
import { PositionsTable } from "../../features/positions/PositionsTable";
import { withBookPrices } from "../../features/terminal/terminalModel";
import { useOrderBooks } from "../../features/terminal/useOrderBooks";
import { useCoins } from "../../features/arbitrage/useCoins";
import { coinOf } from "../../entities/coin/model";
import { usePosition, usePositionMutations, usePositionRows } from "../../features/positions/usePositions";
import { getApiErrorMessage } from "../../shared/api/apiErrorModel";
import { ErrorBanner } from "../../shared/ui/ErrorBanner";
import { Panel } from "../../shared/ui/Panel";
import { Spinner } from "../../shared/ui/Spinner";
import type { ExchangeType } from "../../types";
import { startDashboardRefresh } from "../dashboard/dashboardRefresh";
import { useRefreshInterval } from "../../features/refresh/useRefreshInterval";
import { PairHistorySection } from "../pair-analysis/PairHistorySection";
import { usePairHistory } from "../pair-analysis/usePairHistory";

const NO_POSITIONS: never[] = [];

/**
 * An open position: its row from «Мои позиции» on top, the pair's history in the position's own
 * direction, as on the pair analysis page, and the exit terminal in place of the entry one (ADR 0018).
 */
export function PositionPage() {
  const { id } = useParams();
  const navigate = useNavigate();
  const location = useLocation();
  const { position, missing, isLoading, error } = usePosition(id);
  const positions = useMemo(() => position ? [position] : NO_POSITIONS, [position]);
  const pairRows = usePositionRows(positions);
  const { refresh } = pairRows;
  const refreshIntervalMs = useRefreshInterval();
  useEffect(() => startDashboardRefresh(refresh, refreshIntervalMs), [refresh, refreshIntervalMs]);
  const snapshotRow = position ? pairRows.rows[position.id] : undefined;
  // Books the exit terminal loads (nothing is requested here): the row and the terminal close the
  // position at the same best prices. Without them the snapshot's are used.
  const orderBooks = useOrderBooks(position ? [
    { exchange: position.shortExchange, symbol: position.shortSymbol },
    { exchange: position.longExchange, symbol: position.longSymbol },
  ] : [], false);
  const row = snapshotRow ? withBookPrices(snapshotRow, orderBooks.books) : undefined;
  const shownRows = position && row ? { [position.id]: row } : pairRows.rows;
  const mutations = usePositionMutations();
  const coins = useCoins(Boolean(position));

  const exchanges = useMemo(() => position ? [position.shortExchange, position.longExchange] as ExchangeType[] : [],
    [position]);
  const direction = position ? { short: position.shortExchange, long: position.longExchange } : null;
  const pairHistory = usePairHistory({
    symbol: position?.symbol ?? "",
    exchanges,
    enabled: Boolean(position),
    direction,
    liveRow: snapshotRow,
    symbolByExchange: position ? { [position.shortExchange]: position.shortSymbol, [position.longExchange]: position.longSymbol } : {},
    savedLegs: position ? [
      { exchange: position.shortExchange, symbol: position.shortSymbol },
      { exchange: position.longExchange, symbol: position.longSymbol },
    ] : undefined,
    currentRows: snapshotRow ? [snapshotRow] : NO_POSITIONS,
    currentUpdatedAt: pairRows.updatedAt,
    entryAt: position ? Date.parse(position.openedAtUtc) : null,
  });

  // Back to the list as it was; a position opened by a link has no list behind it.
  const goBack = () => {
    if (location.key !== "default") navigate(-1);
    else navigate("/positions");
  };
  const backButton = (
    <button type="button" className="dashboard-control whitespace-nowrap font-normal" onClick={goBack} title="К списку позиций">
      ← Позиции
    </button>
  );
  const toList = () => navigate("/positions", { replace: true });
  const coin = position ? coinOf(position.symbol) : "";
  const errorMessage = error ?? pairHistory.history.error
    ?? (pairRows.error ? getApiErrorMessage(pairRows.error, "Не удалось обновить цены позиции") : null);

  return (
    <div className="min-h-screen text-[var(--tg-text)]" style={{ backgroundColor: "var(--tg-bg)" }}>
      <main className="max-w-[1920px] mx-auto p-1.5 flex flex-col lg:h-dvh lg:min-h-[760px]">
        {errorMessage && <ErrorBanner message={errorMessage} />}

        <Panel className="px-3 py-2 shrink-0">
          {position && !(pairRows.loading && !row) ? (
            <div className="overflow-x-auto">
              <PositionsTable positions={positions} rows={shownRows} symbolHeader={backButton} />
            </div>
          ) : (
            <div className="flex flex-wrap items-center gap-3">
              {backButton}
              {isLoading || (position && pairRows.loading) ? (
                <span className="flex items-center gap-2 panel-text text-[var(--tg-text-secondary)]" role="status">
                  <Spinner className="h-4 w-4" /> Загрузка позиции...
                </span>
              ) : missing ? (
                <span className="panel-text text-[var(--tg-text-secondary)]">Позиция не найдена: её удалили.</span>
              ) : null}
            </div>
          )}
          {position?.closedAtUtc && (
            <p className="mt-1 panel-text text-[var(--tg-text-secondary)]">Позиция закрыта.</p>
          )}
        </Panel>

        {position && (
          <div className="mt-1.5 flex gap-1.5 min-h-[520px] lg:min-h-0 lg:flex-1">
            <PairHistorySection coin={coin} exchanges={exchanges} direction={direction} showLegs={!row} data={pairHistory} />
            <ExitTerminal
              position={position}
              row={row}
              coins={coins}
              saving={mutations.save.isPending}
              busy={mutations.close.isPending || mutations.remove.isPending}
              error={mutations.error}
              onSave={(request, done) => mutations.save.mutate({ id: position.id, request }, { onSuccess: done })}
              onEditCancel={() => mutations.save.reset()}
              onClose={() => mutations.close.mutate(position.id, { onSuccess: toList })}
              onDelete={() => mutations.remove.mutate(position.id, { onSuccess: toList })}
            />
          </div>
        )}
      </main>
    </div>
  );
}
