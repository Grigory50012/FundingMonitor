import { useEffect } from "react";
import { PercentFilter, ResetButton } from "./ArbitrageControls";
import { ArbitrageTable, type ArbitrageRow } from "./ArbitrageTable";
import { useQuery } from "@tanstack/react-query";
import { CompactFilter } from "../filters/CompactFilter";
import { apiClient } from "../../shared/api/client";
import { useLocalStorage } from "../../shared/hooks/useLocalStorage";
import { parsePercent } from "../../widgets/dashboard/useDashboardData";
import { parseUsdAmount } from "../../shared/lib/usdAmount";
import type { ExchangeType } from "../../types";
import type { components } from "../../types/generated/api";

type Row = components["schemas"]["FuturesArbitrageDto"];
const defaults = { symbol: "", exchanges: [] as ExchangeType[], minPriceSpreadPercent: "", maxAdverseAprPercent: "", minVolume24hUsd: "" };
const fields = [
  ["minPriceSpreadPercent", "Минимальный спред цены, %", "Спред цены от"],
  ["maxAdverseAprPercent", "Максимальный расход по APR, %", "Расход APR до"],
] as const;
interface Props {
  availableSymbols: string[];
  /** Auto-refresh on and the cursor not over the table. */
  autoRefresh: boolean;
  onSelect: (row: ArbitrageRow) => void;
  onUpdatedAt: (updatedAt: number) => void;
  onHoverChange: (hovered: boolean) => void;
}

export function FuturesPanel({ availableSymbols, autoRefresh, onSelect, onUpdatedAt, onHoverChange }: Props) {
  const [saved, setFilters] = useLocalStorage("arbitrage.futures.filters", defaults);
  // Filters saved before a filter was added lack its key: it gets the default.
  const filters = { ...defaults, ...saved };
  const update = setFilters;
  const valid = fields.every(([key]) => !filters[key].trim() || parsePercent(filters[key]) !== undefined) &&
    (!filters.minVolume24hUsd.trim() || parseUsdAmount(filters.minVolume24hUsd) !== undefined);
  const params = {
    symbol: filters.symbol || undefined, exchanges: filters.exchanges.join(",") || undefined,
    minPriceSpreadPercent: parsePercent(filters.minPriceSpreadPercent),
    maxAdverseAprPercent: parsePercent(filters.maxAdverseAprPercent),
    minVolume24hUsd: parseUsdAmount(filters.minVolume24hUsd),
  };
  const query = useQuery({ queryKey: ["arbitrage", "futures", params], enabled: valid,
    queryFn: async ({ signal }) => (await apiClient.get<Row[]>("/Arbitrage/futures", { params, signal })).data,
    refetchInterval: autoRefresh ? 5000 : false, refetchOnWindowFocus: false });
  useEffect(() => onUpdatedAt(query.dataUpdatedAt), [query.dataUpdatedAt, onUpdatedAt]);
  return <>
    <div className="mb-4 flex flex-wrap items-center gap-2 text-xs">
      <CompactFilter selectedSymbol={filters.symbol} onSymbolChange={symbol => update({ ...filters, symbol })}
        selectedExchanges={filters.exchanges} onExchangesChange={exchanges => update({ ...filters, exchanges })} availableSymbols={availableSymbols}/>
      {fields.map(([key, label, prefix]) => <PercentFilter key={key} field={key} label={label} prefix={prefix} value={filters[key]}
        onChange={value => update({ ...filters, [key]: value })} />)}
      <PercentFilter field="futuresMinVolume24hUsd" label="Минимальный объём торгов за 24 ч на каждой из двух бирж, $ (например 500K или 1M)"
        prefix="Объём от" unit="$" value={filters.minVolume24hUsd} onChange={value => update({ ...filters, minVolume24hUsd: value })} />
      <ResetButton filters={filters} defaults={defaults} onReset={() => update(defaults)} />
    </div>
    {!valid ? <p>Введите число от 0</p> : query.isError ? <p role="alert">Не удалось загрузить арбитраж фьючерсов</p>
      : <div className="flex-1 min-h-0" onMouseEnter={() => onHoverChange(true)} onMouseLeave={() => onHoverChange(false)}><ArbitrageTable futures data={query.data ?? []} filtersKey={JSON.stringify(params)} isLoading={query.isPending}
          onArbitrageClick={onSelect} /></div>}
  </>;
}
