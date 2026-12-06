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

/** How fresh the table is; while the cursor is over the table, updates wait so rows do not jump. */
export function RefreshStatus({updatedAt, autoRefresh, paused}: {updatedAt: number; autoRefresh: boolean; paused: boolean}) {
  const [now, setNow] = useState(() => Date.now());
  useEffect(() => {
    const id = window.setInterval(() => setNow(Date.now()), 1_000);
    return () => window.clearInterval(id);
  }, []);
  if (!updatedAt) return null;
  const age = Math.max(0, now - updatedAt);
  return (
    <span className="whitespace-nowrap text-xs tabular-nums text-[var(--tg-text-tertiary)]" aria-live="off"
      title={paused ? "Пока курсор над таблицей, строки не обновляются и не перескакивают. Уведите курсор, чтобы продолжить" : undefined}>
      {autoRefresh && paused ? "пауза · " : ""}обновлено {age < 2_000 ? "только что" : `${formatAge(age)} назад`}
    </span>
  );
}

export function ArbitrageActions({autoRefresh, setAutoRefresh, onReset}: {autoRefresh: boolean; setAutoRefresh: (value: boolean) => void; onReset: () => void}) {
  return (
<div className="ml-auto flex shrink-0 items-center gap-2">
              <button
                type="button"
                className="dashboard-control text-[var(--tg-text-secondary)] hover:text-[var(--tg-text)]"
                onClick={onReset}
              >
                Сбросить
              </button>
              <label className="dashboard-control cursor-pointer" title="Обновлять арбитражные возможности каждые 5 секунд">
                <input
                  className="peer sr-only"
                  type="checkbox"
                  role="switch"
                  checked={autoRefresh}
                  onChange={(event) => setAutoRefresh(event.target.checked)}
                />
                <span aria-hidden="true" className="flex h-4 w-7 shrink-0 items-center rounded-full bg-[var(--tg-hint)] p-0.5 transition-colors peer-checked:bg-[var(--tg-button)] peer-checked:[&>span]:translate-x-3">
                  <span className="size-3 rounded-full bg-white transition-transform" />
                </span>
                <span>Автообновление</span>
              </label>
            </div>
  );
}
