import type React from "react";
import { SegmentedControl } from "../../shared/ui/SegmentedControl";
import type { ExchangeType } from "../../types";
import { CompactFilter } from "./CompactFilter";
import { NumericFilter, ResetButton } from "./FilterControls";
import { ASSET_FILTER_OPTIONS, toAssetFilter, type AssetFilter, type NumericFilterSpec } from "./filtersModel";

/** Filters every table tab has: a coin, the exchanges of both legs and the asset type. */
type BaseFilters = { symbol: string; exchanges: ExchangeType[]; assetType: string };

/**
 * Filter row of a table tab: coin and exchanges, asset type with `afterAssetType` next to it
 * (the favorites toggle), numeric chips, the tab's own toggles
 * (`children`), and «Сбросить» once some filter is set.
 */
export function FilterBar<T extends BaseFilters, K extends keyof T & string>({
  filters, defaults, numeric, update, reset, availableSymbols, afterAssetType, children,
}: {
  filters: T;
  defaults: T;
  numeric: readonly NumericFilterSpec<K>[];
  update: <F extends keyof T>(key: F, value: T[F]) => void;
  reset: () => void;
  availableSymbols: string[];
  afterAssetType?: React.ReactNode;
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
      <SegmentedControl<AssetFilter> options={ASSET_FILTER_OPTIONS} value={toAssetFilter(filters.assetType)}
        onChange={(value) => update("assetType", value as T["assetType"])} ariaLabel="Тип актива" />
      {afterAssetType}
      {numeric.map(({ key, id, label, prefix, unit }) => (
        <NumericFilter key={key} id={id} label={label} prefix={prefix} unit={unit} value={filters[key] as string}
          onChange={(value) => update(key, value as T[K])} />
      ))}
      {children}
      <ResetButton filters={filters} defaults={defaults} onReset={reset} />
    </div>
  );
}
