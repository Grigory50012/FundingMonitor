import type { ArbitrageRow } from "./arbitrageRowModel";

export type SortColumn = "aprSpread" | "spreadApr3d" | "priceSpreadPercent" | "symbol";
export type SortDirection = "asc" | "desc" | null;
export type SortConfig = { column: SortColumn; direction: SortDirection };

const SORT_COLUMNS: readonly SortColumn[] = ["aprSpread", "spreadApr3d", "priceSpreadPercent", "symbol"];
const SORT_DIRECTIONS: readonly SortDirection[] = [null, "asc", "desc"];

/** The metric that picks the best pair of a coin: APR for funding, price spread for futures. */
export type BestMetric = "aprSpread" | "priceSpreadPercent";

export function bestMetric(futures: boolean): BestMetric {
  return futures ? "priceSpreadPercent" : "aprSpread";
}

/** Best values on top by default. */
export function defaultSort(futures: boolean): SortConfig {
  return { column: bestMetric(futures), direction: "desc" };
}

/** A sort saved in the browser is user data: accept only a known column and direction. */
export function isSortConfig(value: unknown): value is SortConfig {
  if (!value || typeof value !== "object") return false;
  const sort = value as SortConfig;
  return SORT_COLUMNS.includes(sort.column) && SORT_DIRECTIONS.includes(sort.direction);
}

/** Clicking a header cycles: numeric columns desc → asc → off (best values first), symbol asc → desc → off. */
export function nextSort(previous: SortConfig, column: SortColumn): SortConfig {
  const first: SortDirection = column === "symbol" ? "asc" : "desc";
  const second: SortDirection = first === "desc" ? "asc" : "desc";
  if (previous.column !== column || previous.direction === null) return { column, direction: first };
  return { column, direction: previous.direction === first ? second : null };
}

function sortValue(row: ArbitrageRow, column: Exclude<SortColumn, "symbol">) {
  if (column === "aprSpread") return row.aprSpread;
  if (column === "spreadApr3d") return "spreadApr3d" in row ? row.spreadApr3d ?? null : null;
  return row.priceSpreadPercent;
}

/** Comparator for the sort; rows without a value go last in either direction. Off keeps the API order. */
export function compareRows(sort: SortConfig, a: ArbitrageRow, b: ArbitrageRow) {
  const { column, direction } = sort;
  if (!direction) return 0;
  const multiplier = direction === "asc" ? 1 : -1;
  if (column === "symbol") return a.symbol.localeCompare(b.symbol) * multiplier;
  const valueA = sortValue(a, column);
  const valueB = sortValue(b, column);
  if (valueA === null) return valueB === null ? 0 : 1;
  if (valueB === null) return -1;
  return (valueA - valueB) * multiplier;
}

export type SymbolGroup<T extends ArbitrageRow = ArbitrageRow> = { symbol: string; best: T; others: T[] };

/**
 * Rows grouped by coin. The best pair by `metric` leads its group whatever the sort, so a coin
 * is shown by its best pair; groups and the other pairs of a coin follow the sort.
 */
export function groupBySymbol<T extends ArbitrageRow>(rows: readonly T[], metric: BestMetric, sort: SortConfig): SymbolGroup<T>[] {
  const bySymbol = new Map<string, T[]>();
  for (const row of rows) {
    const group = bySymbol.get(row.symbol);
    if (group) group.push(row);
    else bySymbol.set(row.symbol, [row]);
  }
  const compare = (a: T, b: T) => compareRows(sort, a, b);
  const groups: SymbolGroup<T>[] = [];
  for (const [symbol, items] of bySymbol) {
    const best = items.reduce((current, item) =>
      (item[metric] ?? -Infinity) > (current[metric] ?? -Infinity) ? item : current,
    );
    groups.push({ symbol, best, others: items.filter((item) => item !== best).sort(compare) });
  }
  return groups.sort((a, b) => compare(a.best, b.best));
}
