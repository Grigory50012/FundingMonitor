import React, { useCallback, useMemo, useState } from "react";
import { useNow } from "../../shared/hooks/useNow";
import { buildPriceFormats } from "../../shared/lib/priceFormat";
import { Spinner } from "../../shared/ui/Spinner";
import type { ArbitrageRow } from "./arbitrageRowModel";
import { bestMetric, groupBySymbol } from "./arbitrageSortModel";
import { isSelectedPair, priceSamples } from "./arbitrageTableModel";
import { PairRows } from "./table/PairRows";
import { GroupMemberSymbol, SymbolCell } from "./table/SymbolCell";
import { TableColumns, TableHeader } from "./table/TableHeader";
import { TablePager } from "./table/TablePager";
import { PAGE_SIZES, usePageSettings, usePagination, useSavedScroll, useTableSort } from "./table/useTableState";

interface ArbitrageTableProps {
  data: ArbitrageRow[];
  futures?: boolean;
  filtersKey?: string;
  isLoading?: boolean;
  onArbitrageClick?: (row: ArbitrageRow) => void;
  /** Last opened pair; its rows are highlighted. */
  selected?: { symbol: string; short: string; long: string } | null;
  /** One pair outside the table (the pair panel): no sorting, paging or saved scroll, lower rows. */
  standalone?: boolean;
  /** Replaces the «Символ» header, e.g. with the pair panel's back button. */
  symbolHeader?: React.ReactNode;
  /** Shown instead of the table when there are no rows. */
  emptyMessage?: string;
}

/** Countdowns to the next payment tick on their own, also without auto-refresh. */
const COUNTDOWN_TICK_MS = 15_000;

export const ArbitrageTable: React.FC<ArbitrageTableProps> = ({
  data,
  futures = false,
  filtersKey = "",
  isLoading = false,
  onArbitrageClick,
  selected = null,
  standalone = false,
  symbolHeader,
  emptyMessage = "Нет арбитражных возможностей",
}) => {
  const priceFormats = useMemo(() => buildPriceFormats(data.flatMap(priceSamples)), [data]);
  const { page, setPage, pageSize, setPageSize } = usePageSettings(futures);
  const { sort, toggleSort } = useTableSort(futures, standalone, () => setPage(1));
  const [expandedSymbols, setExpandedSymbols] = useState<Set<string>>(new Set());
  const now = useNow(COUNTDOWN_TICK_MS);

  const toggleExpand = useCallback((symbol: string) => {
    setExpandedSymbols((prev) => {
      const next = new Set(prev);
      if (next.has(symbol)) next.delete(symbol);
      else next.add(symbol);
      return next;
    });
  }, []);

  const groups = useMemo(() => groupBySymbol(data, bestMetric(futures), sort), [data, futures, sort]);
  const pagination = usePagination(groups, { page, setPage, pageSize, filtersKey, isLoading, standalone });
  const { scrollRef, onScroll } = useSavedScroll(
    standalone ? null : futures ? "futures" : "funding",
    `${pagination.page}|${pageSize}|${filtersKey}|${JSON.stringify(sort)}`,
  );

  if (isLoading) {
    return (
      <div className="flex h-full items-center justify-center" role="status">
        <div className="text-center text-[var(--tg-text-secondary)]">
          <Spinner className="mx-auto mb-4 h-12 w-12" />
          <p>Загрузка арбитражных данных...</p>
        </div>
      </div>
    );
  }

  if (groups.length === 0) {
    return (
      <div className="flex items-center justify-center h-full" style={{ color: "var(--tg-text-tertiary)" }}>
        <p>{emptyMessage}</p>
      </div>
    );
  }

  return (
    <div className={standalone ? "shrink-0" : "h-full flex flex-col"}>
      <div ref={scrollRef} onScroll={onScroll}
        className={standalone ? "overflow-x-auto" : "flex-1 min-h-0 overflow-auto [scrollbar-gutter:stable]"}>
        <table className={`w-full table-fixed panel-text ${standalone ? "[&_th]:px-2 [&_th]:py-1.5 [&_td]:py-1.5" : ""} border-separate border-spacing-0 ${futures ? "[&_td]:px-1 [&_th]:px-1 [&_td_div]:flex-wrap [&_th_div]:flex-wrap [&_th_button]:flex-wrap" : "min-w-[1100px]"} [&_tbody_td]:border-b [&_tbody_td]:border-[var(--tg-border)] [&_td]:break-words`}>
          <TableColumns futures={futures} standalone={standalone} />
          <TableHeader futures={futures} standalone={standalone} symbolHeader={symbolHeader}
            sort={sort} onSort={toggleSort} now={now} />
          {pagination.items.map((group) => {
            const isExpanded = expandedSymbols.has(group.symbol);
            return (
              <React.Fragment key={group.symbol}>
                <PairRows
                  row={group.best}
                  priceFormats={priceFormats}
                  now={now}
                  selected={isSelectedPair(group.best, selected)}
                  onClick={onArbitrageClick}
                  showHistoryApr={!standalone}
                  group={isExpanded && group.others.length > 0 ? "first" : undefined}
                  symbolCell={
                    <SymbolCell symbol={group.best.symbol} assetType={group.best.assetType} otherPairs={group.others.length} expanded={isExpanded}
                      onToggle={() => toggleExpand(group.symbol)} />
                  }
                />
                {isExpanded && group.others.map((item, index) => (
                  <PairRows
                    key={`${item.symbol}-${item.exchangeA}-${item.exchangeB}`}
                    row={item}
                    priceFormats={priceFormats}
                    now={now}
                    selected={isSelectedPair(item, selected)}
                    onClick={onArbitrageClick}
                    group={index === group.others.length - 1 ? "last" : "middle"}
                    symbolCell={<GroupMemberSymbol symbol={item.symbol} />}
                  />
                ))}
              </React.Fragment>
            );
          })}
        </table>
      </div>
      {!standalone && (
        <TablePager
          start={pagination.start}
          end={pagination.end}
          total={groups.length}
          page={pagination.page}
          pageCount={pagination.pageCount}
          pageSize={pageSize}
          pageSizes={PAGE_SIZES}
          onPageChange={setPage}
          onPageSizeChange={(size) => { setPageSize(size); setPage(1); }}
        />
      )}
    </div>
  );
};
