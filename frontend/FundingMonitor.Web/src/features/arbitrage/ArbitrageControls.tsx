import { useEffect, useState } from "react";
import { parsePercent } from "../../widgets/dashboard/useDashboardData";
import { parseUsdAmount } from "../../shared/lib/usdAmount";
import { formatAge } from "./arbitrageTableModel";

const UNITS = {
  "%": { parse: parsePercent, error: "Введите число от 0" },
  "$": { parse: parseUsdAmount, error: "Введите сумму, например 500K или 1,5M" },
} as const;

/**
 * Numeric filter as a chip: a short visible name ("APR от"), a value that grows with
 * its text, and the accent once a value is set. "%" goes after the value, "$" before it.
 */
export function PercentFilter({field, label, prefix, value, onChange, unit = "%"}: {
  field: string;
  /** Full name, for the tooltip and screen readers. */
  label: string;
  /** Short visible name, e.g. "APR от". */
  prefix: string;
  value: string;
  onChange: (value: string) => void;
  unit?: keyof typeof UNITS;
}) {
  const filled = !!value.trim();
  const invalid = filled && UNITS[unit].parse(value) === undefined;
  return (
    <label className="dashboard-control relative cursor-text gap-1" title={invalid ? UNITS[unit].error : label}
      data-active={filled && !invalid} data-invalid={invalid}>
      <span className={filled ? "opacity-70" : "text-[var(--tg-text-secondary)]"}>{prefix}</span>
      {filled && unit === "$" && <span className="-mr-1 opacity-70">$</span>}
      <input
        className="h-full min-w-0 bg-transparent text-center tabular-nums outline-none placeholder:text-[var(--tg-hint)]"
        style={{ width: `${Math.max(value.length, filled ? 1 : 5) + 0.5}ch` }}
        inputMode="decimal"
        placeholder="любой"
        value={value}
        aria-label={label}
        aria-invalid={invalid}
        aria-describedby={invalid ? `${field}-error` : undefined}
        onChange={(event) => onChange(event.target.value)}
      />
      {filled && unit === "%" && <span className="opacity-70">%</span>}
      {invalid && <span id={`${field}-error`} className="sr-only">{UNITS[unit].error}</span>}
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

/** Whether any filter differs from its default; key order and extra saved keys do not matter. */
function filtersChanged<T extends object>(filters: T, defaults: T) {
  return (Object.keys(defaults) as (keyof T)[]).some((key) =>
    JSON.stringify(filters[key] ?? defaults[key]) !== JSON.stringify(defaults[key]));
}

/** Shown only when some filter is set. */
export function ResetButton<T extends object>({filters, defaults, onReset}: {filters: T; defaults: T; onReset: () => void}) {
  if (!filtersChanged(filters, defaults)) return null;
  return (
    <button
      type="button"
      className="ml-auto h-7 rounded-lg px-2 font-medium text-[var(--tg-text-secondary)] transition-colors hover:text-[var(--accent)]"
      style={{ fontSize: "var(--panel-text-size)" }}
      onClick={onReset}
    >
      Сбросить
    </button>
  );
}
