import { filtersChanged, type NumericUnit } from "./filtersModel";
import { NUMERIC_UNITS } from "./numericUnits";

/**
 * Numeric filter as a chip: a short visible name ("APR от"), a value that grows with
 * its text, and the accent once a value is set. "%" goes after the value, "$" before it.
 */
export function NumericFilter({id, label, prefix, value, onChange, unit = "%"}: {
  /** Id of the error text, unique on the page. */
  id: string;
  /** Full name, for the tooltip and screen readers. */
  label: string;
  /** Short visible name, e.g. "APR от". */
  prefix: string;
  value: string;
  onChange: (value: string) => void;
  unit?: NumericUnit;
}) {
  const filled = !!value.trim();
  const invalid = filled && NUMERIC_UNITS[unit].parse(value) === undefined;
  return (
    <label className="dashboard-control relative cursor-text gap-1" title={invalid ? NUMERIC_UNITS[unit].error : label}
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
        aria-describedby={invalid ? `${id}-error` : undefined}
        onChange={(event) => onChange(event.target.value)}
      />
      {filled && unit === "%" && <span className="opacity-70">%</span>}
      {invalid && <span id={`${id}-error`} className="sr-only">{NUMERIC_UNITS[unit].error}</span>}
    </label>
  );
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
