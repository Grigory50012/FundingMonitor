import { useEffect } from "react";
import { STORAGE_KEYS } from "../../config/storageKeys";
import type { ExchangeType } from "../../types";
import { FilterBar } from "../filters/FilterBar";
import { assetTypeParam, toAssetFilter, type NumericFilterSpec } from "../filters/filtersModel";
import { usePersistedFilters } from "../filters/usePersistedFilters";
import { ArbitrageTable } from "./ArbitrageTable";
import { FavoritesToggle } from "./FavoritesToggle";
import { HiddenCoinsMenu } from "./HiddenCoinsMenu";
import { useVisibleRows } from "./useCoinLists";
import { tableVisibility } from "./arbitrageRefreshOptions";
import { getApiErrorMessage } from "../../shared/api/apiErrorModel";
import { ErrorBanner } from "../../shared/ui/ErrorBanner";
import type { ArbitrageRow } from "./arbitrageRowModel";
import { useFuturesArbitrage } from "./useFuturesArbitrage";

const DEFAULT_FILTERS = { symbol: "", exchanges: [] as ExchangeType[], minPriceSpreadPercent: "", maxAdverseAprPercent: "", minVolume24hUsd: "",
  assetType: "all" as string, favoritesOnly: false };
type NumericKey = "minPriceSpreadPercent" | "maxAdverseAprPercent" | "minVolume24hUsd";
const NUMERIC_FILTERS: NumericFilterSpec<NumericKey>[] = [
  { key: "minPriceSpreadPercent", id: "minPriceSpreadPercent", unit: "%", label: "Минимальный спред цены, %", prefix: "Спред цены от" },
  { key: "maxAdverseAprPercent", id: "maxAdverseAprPercent", unit: "%", label: "Максимальный расход по APR, %", prefix: "Расход APR до" },
  { key: "minVolume24hUsd", id: "futuresMinVolume24hUsd", unit: "$",
    label: "Минимальный объём торгов за 24 ч на каждой из двух бирж, $ (например 500K или 1M)", prefix: "Объём от" },
];

const NO_ROWS: never[] = [];

interface Props {
  availableSymbols: string[];
  /** Auto-refresh on and the cursor not over the table. */
  autoRefresh: boolean;
  onSelect: (row: ArbitrageRow) => void;
  /** Last opened pair; its rows are highlighted. */
  selected?: { symbol: string; short: string; long: string } | null;
  onUpdatedAt: (updatedAt: number) => void;
  onHoverChange: (hovered: boolean) => void;
}

export function FuturesPanel({ availableSymbols, autoRefresh, onSelect, selected, onUpdatedAt, onHoverChange }: Props) {
  const { filters, values, valid, update, reset } = usePersistedFilters(STORAGE_KEYS.futuresFilters, DEFAULT_FILTERS, NUMERIC_FILTERS);
  const params = {
    symbol: filters.symbol || undefined, exchanges: filters.exchanges.join(",") || undefined,
    minPriceSpreadPercent: values.minPriceSpreadPercent,
    maxAdverseAprPercent: values.maxAdverseAprPercent,
    minVolume24hUsd: values.minVolume24hUsd,
    assetType: assetTypeParam(toAssetFilter(filters.assetType)),
  };
  const query = useFuturesArbitrage(params, valid, autoRefresh);
  const rows = useVisibleRows(query.data ?? NO_ROWS, filters.favoritesOnly);
  useEffect(() => onUpdatedAt(query.dataUpdatedAt), [query.dataUpdatedAt, onUpdatedAt]);
  const show = tableVisibility(query);
  return <>
    <FilterBar filters={filters} defaults={DEFAULT_FILTERS} numeric={NUMERIC_FILTERS} update={update} reset={reset}
      availableSymbols={availableSymbols}
      afterAssetType={<>
        <FavoritesToggle value={filters.favoritesOnly} onChange={(value) => update("favoritesOnly", value)} />
        <HiddenCoinsMenu />
      </>} />
    {valid && show.error && <div role="alert"><ErrorBanner message={getApiErrorMessage(query.error, "Не удалось загрузить арбитраж фьючерсов")} /></div>}
    {!valid ? <p>Введите число от 0</p> : show.table && <div className="flex-1 min-h-0" onMouseEnter={() => onHoverChange(true)} onMouseLeave={() => onHoverChange(false)}><ArbitrageTable futures data={rows}
          filtersKey={JSON.stringify({ ...params, favoritesOnly: filters.favoritesOnly })}
          emptyMessage={filters.favoritesOnly ? "Нет возможностей по избранным монетам" : undefined} isLoading={query.isPending}
          onArbitrageClick={onSelect} selected={selected} /></div>}
  </>;
}
