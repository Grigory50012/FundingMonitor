import { useNow } from "../../shared/hooks/useNow";
import { SelectMenu } from "../../shared/ui/SelectMenu";
import { REFRESH_INTERVALS_MS, type RefreshIntervalMs } from "../refresh/refreshIntervalModel";
import { setRefreshInterval, useRefreshInterval } from "../refresh/useRefreshInterval";
import { formatAge } from "./arbitrageTableModel";

const INTERVAL_OPTIONS = REFRESH_INTERVALS_MS.map((ms) => ({
  value: String(ms),
  label: `${ms / 1_000} с`,
  title: `Обновлять каждые ${ms / 1_000} секунд, на всех страницах`,
}));

/**
 * How fresh the table is, the auto-refresh interval (shared by every page) and a
 * pause/resume button. While the cursor is over the table, updates wait so rows do not jump.
 */
export function RefreshControl({updatedAt, autoRefresh, setAutoRefresh, paused}: {
  updatedAt: number;
  autoRefresh: boolean;
  setAutoRefresh: (value: boolean) => void;
  paused: boolean;
}) {
  const now = useNow(1_000);
  const intervalMs = useRefreshInterval();
  const age = Math.max(0, now - updatedAt);
  const ageText = !updatedAt ? "" : `обновлено ${age < 2_000 ? "только что" : `${formatAge(age)} назад`}`;
  const state = !autoRefresh ? "остановлено" : paused ? "пауза" : "";
  return (
    <div className="flex items-center gap-2 text-xs tabular-nums text-[var(--tg-text-tertiary)]">
      <span className="whitespace-nowrap" aria-live="off"
        title={autoRefresh && paused ? "Пока курсор над таблицей, строки не обновляются и не перескакивают" : undefined}>
        {[state, ageText].filter(Boolean).join(" · ")}
      </span>
      <SelectMenu
        ariaLabel="Частота автообновления"
        title="Частота автообновления, на всех страницах"
        value={String(intervalMs)}
        onChange={(value) => setRefreshInterval(Number(value) as RefreshIntervalMs)}
        options={INTERVAL_OPTIONS}
        align="right"
      />
      <button
        type="button"
        className="icon-button"
        aria-pressed={!autoRefresh}
        aria-label={autoRefresh ? "Остановить автообновление" : "Возобновить автообновление"}
        title={autoRefresh ? `Остановить автообновление (каждые ${intervalMs / 1_000} секунд)` : "Возобновить автообновление"}
        onClick={() => setAutoRefresh(!autoRefresh)}
      >
        {autoRefresh ? "⏸︎" : "▶︎"}
      </button>
    </div>
  );
}
