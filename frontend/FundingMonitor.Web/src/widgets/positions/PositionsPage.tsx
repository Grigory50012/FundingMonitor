import { useEffect, useState } from "react";
import { useLocation, useNavigate } from "react-router";
import { PositionForm } from "../../features/positions/PositionForm";
import { PositionsTable } from "../../features/positions/PositionsTable";
import { positionPath, readPositionDraft } from "../../features/positions/positionsModel";
import { useCoins } from "../../features/arbitrage/useCoins";
import { useOpenPositions, usePositionMutations, usePositionRows } from "../../features/positions/usePositions";
import { getApiErrorMessage } from "../../shared/api/apiErrorModel";
import { ErrorBanner } from "../../shared/ui/ErrorBanner";
import { Panel } from "../../shared/ui/Panel";
import { Spinner } from "../../shared/ui/Spinner";
import { startDashboardRefresh } from "../dashboard/dashboardRefresh";
import { useRefreshInterval } from "../../features/refresh/useRefreshInterval";
import { MainSwitch } from "../dashboard/MainSwitch";

/**
 * Main page, "My positions": open positions entered by the user, each in its own direction and valued
 * at the current quotes, whatever the arbitrage table shows for the pair (ADR 0018).
 */
export function PositionsPage() {
  const navigate = useNavigate();
  const location = useLocation();
  // The entry terminal opens this page with the position it calculated.
  const draft = readPositionDraft(location.state);
  const [adding, setAdding] = useState(draft != null);
  const { positions, isLoading, error } = useOpenPositions();
  const pairRows = usePositionRows(positions);
  const { refresh } = pairRows;
  const refreshIntervalMs = useRefreshInterval();
  useEffect(() => startDashboardRefresh(refresh, refreshIntervalMs), [refresh, refreshIntervalMs]);
  const mutations = usePositionMutations();
  const coins = useCoins(adding);

  const closeForm = () => {
    setAdding(false);
    mutations.save.reset();
    // The draft has been used: going back and forth must not open the form again.
    if (draft) navigate(location.pathname, { replace: true, state: null });
  };

  const errorMessage = error ?? (pairRows.error ? getApiErrorMessage(pairRows.error, "Не удалось обновить цены позиций") : null);

  return (
    <div className="min-h-screen text-[var(--tg-text)]" style={{ backgroundColor: "var(--tg-bg)" }}>
      <main className="max-w-[1920px] mx-auto p-1.5">
        {errorMessage && <ErrorBanner message={errorMessage} />}
        <Panel className="p-3 flex flex-col min-h-[clamp(480px,calc(100dvh-0.75rem),1400px)]">
          <h1 className="sr-only">Мои позиции</h1>
          <div className="mb-3 flex flex-wrap items-center justify-between gap-3">
            <MainSwitch value="positions" />
            {!adding && (
              <button type="button" className="dashboard-control" onClick={() => setAdding(true)}
                title="Добавить открытую позицию: монета, биржи, размер и цена входа каждой ноги">
                + Добавить
              </button>
            )}
          </div>

          {adding && (
            <div className="mb-3 rounded-lg bg-[var(--tg-bg-tertiary)]/40 p-2">
              <PositionForm initial={draft} coins={coins} saving={mutations.save.isPending} error={mutations.error}
                onCancel={closeForm}
                onSave={(request) => mutations.save.mutate({ request }, { onSuccess: closeForm })} />
            </div>
          )}

          {isLoading ? (
            <div className="flex items-center gap-3 py-3 text-[var(--tg-text-secondary)]" role="status">
              <Spinner className="h-5 w-5" /> Загрузка позиций...
            </div>
          ) : positions.length === 0 ? (
            !adding && (
              <p className="py-3 text-[var(--tg-text-secondary)]">
                Открытых позиций нет. Добавьте позицию кнопкой «Добавить» или нажмите «Отслеживать» в терминале входа на странице пары.
              </p>
            )
          ) : (
            <div className="overflow-x-auto">
              <PositionsTable positions={positions} rows={pairRows.rows} onOpen={(position) => navigate(positionPath(position.id))} />
              <p className="mt-2 panel-caption text-[var(--tg-text-tertiary)]">
                P&L — по цене маркировки, как на биржах, без комиссий и выплат финансирования. Цены обновляются каждые {refreshIntervalMs / 1_000} с.
              </p>
            </div>
          )}
        </Panel>
      </main>
    </div>
  );
}
