import type React from "react";
import type { ExchangeType } from "../../types";
import { CompactFilter } from "./CompactFilter";
import { NumericFilter, ResetButton } from "./FilterControls";
import type { NumericFilterSpec } from "./filtersModel";

/** Filters every table tab has: a coin and the exchanges of both legs. */
type BaseFilters = { symbol: string; exchanges: ExchangeType[] };

/**
 * Filter row of a table tab: coin and exchanges, numeric chips, the tab's own toggles
 * (`children`), and «Сбросить» once some filter is set.
 */
export function FilterBar<T extends BaseFilters, K extends keyof T & string>({
  filters, defaults, numeric, update, reset, availableSymbols, children,
}: {
  filters: T;
  defaults: T;
  numeric: readonly NumericFilterSpec<K>[];
  update: <F extends keyof T>(key: F, value: T[F]) => void;
  reset: () => void;
  availableSymbols: string[];
  children?: React.ReactNode;
}) {
  return (
    <div className="mb-4 flex flex-wrap items-center gap-2 text-xs">
      <CompactFilter
        selectedExchanges={filters.exchanges}
        onExchangesChange={(exchanges) => update("exchanges", exchanges as T["exchanges"])}
        selectedSymbol={filters.symbol}
        onSymbolChange={(symbol) => update("symbol", symbol as T["symbol"])}
        availableSymbols={availableSymbols}
      />
      {numeric.map(({ key, id, label, prefix, unit }) => (
        <NumericFilter key={key} id={id} label={label} prefix={prefix} unit={unit} value={filters[key] as string}
          onChange={(value) => update(key, value as T[K])} />
      ))}
      {children}
      <ResetButton filters={filters} defaults={defaults} onReset={reset} />
    </div>
  );
}
