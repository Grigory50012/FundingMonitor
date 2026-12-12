import { useNow } from "../../shared/hooks/useNow";
import { formatAge } from "./arbitrageTableModel";

/**
 * How fresh the table is, with a pause/resume button. While the cursor is over the
 * table, updates wait so rows do not jump.
 */
export function RefreshControl({updatedAt, autoRefresh, setAutoRefresh, paused}: {
  updatedAt: number;
  autoRefresh: boolean;
  setAutoRefresh: (value: boolean) => void;
  paused: boolean;
}) {
  const now = useNow(1_000);
  const age = Math.max(0, now - updatedAt);
  const ageText = !updatedAt ? "" : `обновлено ${age < 2_000 ? "только что" : `${formatAge(age)} назад`}`;
  const state = !autoRefresh ? "остановлено" : paused ? "пауза" : "";
  return (
    <div className="flex items-center gap-2 text-xs tabular-nums text-[var(--tg-text-tertiary)]">
      <span className="whitespace-nowrap" aria-live="off"
        title={autoRefresh && paused ? "Пока курсор над таблицей, строки не обновляются и не перескакивают" : undefined}>
        {[state, ageText].filter(Boolean).join(" · ")}
      </span>
      <button
        type="button"
        className="icon-button"
        aria-pressed={!autoRefresh}
        aria-label={autoRefresh ? "Остановить автообновление" : "Возобновить автообновление"}
        title={autoRefresh ? "Остановить автообновление (каждые 5 секунд)" : "Возобновить автообновление"}
        onClick={() => setAutoRefresh(!autoRefresh)}
      >
        {autoRefresh ? "⏸\uFE0E" : "▶\uFE0E"}
      </button>
    </div>
  );
}
