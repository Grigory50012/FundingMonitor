import { useEffect, useState } from "react";
import { parsePercent } from "../../widgets/dashboard/useDashboardData";
import { formatAge } from "./arbitrageTableModel";

export function PercentFilter({field, label, placeholder, value, compact = false, onChange}: {field: string; label: string; placeholder: string; value: string; compact?: boolean; onChange: (value: string) => void}) {
  const invalid = !!value.trim() && parsePercent(value) === undefined;
  return (
                <label className="flex flex-col gap-1" title={label}>
                  <span className="sr-only">{label}</span>
                  <span className={`dashboard-control has-[[aria-invalid=true]]:border-[var(--tg-negative)] ${compact ? "w-40" : "w-56"}`}>
                    {/* Visible name, so a filled-in filter still says what it is. */}
                    <span aria-hidden="true" className="shrink-0 whitespace-nowrap text-[var(--tg-hint)]">{placeholder.replace(/,\s*%$/, "")}</span>
                    <input
                      className="h-full min-w-0 flex-1 bg-transparent text-right outline-none placeholder:text-[var(--tg-hint)]"
                      inputMode="decimal"
                      placeholder="любой"
                      value={value}
                      aria-invalid={invalid}
                      aria-describedby={invalid ? `${field}-error` : undefined}
                      onChange={(event) => onChange(event.target.value)}
                    />
                    {value !== "" && <span aria-hidden="true" className="text-xs text-[var(--tg-hint)]">%</span>}
                  </span>
                  {invalid && (
                    <span id={`${field}-error`} className="px-1 text-xs text-[var(--tg-negative)]">
                      Введите число от 0
                    </span>
                  )}
                </label>
  );
}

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
  const [now, setNow] = useState(() => Date.now());
  useEffect(() => {
    const id = window.setInterval(() => setNow(Date.now()), 1_000);
    return () => window.clearInterval(id);
  }, []);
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
        className="dashboard-control size-7 justify-center px-0"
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

/** Shown only when some filter is set. */
export function ResetButton({visible, onReset}: {visible: boolean; onReset: () => void}) {
  if (!visible) return null;
  return (
    <button
      type="button"
      className="dashboard-control ml-auto text-[var(--tg-text-secondary)] hover:text-[var(--tg-text)]"
      onClick={onReset}
    >
      ✕ Сбросить
    </button>
  );
}
