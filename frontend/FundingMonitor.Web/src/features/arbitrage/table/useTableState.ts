import { useLayoutEffect, useRef, useState } from "react";
import type React from "react";
import { STORAGE_KEYS } from "../../../config/storageKeys";
import { useLocalStorage } from "../../../shared/hooks/useLocalStorage";
import { readSession, writeSession } from "../../../shared/lib/sessionStore";
import { defaultSort, isSortConfig, nextSort, type SortColumn } from "../arbitrageSortModel";
import { paginateGroups } from "../arbitragePagination";

export const PAGE_SIZES = [25, 50, 100] as const;

/** Sort of the table, saved per tab; a new sort starts from the first page. */
export function useTableSort(futures: boolean, standalone: boolean, resetPage: () => void) {
  const [sort, setSort] = useLocalStorage(
    futures ? STORAGE_KEYS.futuresSort : STORAGE_KEYS.arbitrageSort,
    defaultSort(futures),
    isSortConfig,
  );
  const toggleSort = (column: SortColumn) => {
    if (standalone) return;
    resetPage();
    setSort((previous) => nextSort(previous, column));
  };
  return { sort, toggleSort };
}

/** Saved page number and page size of the table, per tab. */
export function usePageSettings(futures: boolean) {
  const [page, setPage] = useLocalStorage(futures ? STORAGE_KEYS.futuresPage : STORAGE_KEYS.arbitragePage, 1,
    (value) => typeof value === "number" && Number.isSafeInteger(value) && value > 0);
  const [pageSize, setPageSize] = useLocalStorage<number>(futures ? STORAGE_KEYS.futuresPageSize : STORAGE_KEYS.arbitragePageSize, 25,
    (value) => typeof value === "number" && (PAGE_SIZES as readonly number[]).includes(value));
  return { page, setPage, pageSize, setPageSize };
}

/**
 * The page of groups to show. New filters return to the first page; once data is loaded, a page
 * past the end (the list got shorter) is replaced by the last one. Standalone shows every group
 * and leaves the saved page alone.
 */
export function usePagination<T>(groups: readonly T[], { page, setPage, pageSize, filtersKey, isLoading, standalone }: {
  page: number;
  setPage: (page: number) => void;
  pageSize: number;
  filtersKey: string;
  isLoading: boolean;
  standalone: boolean;
}) {
  const [previousFiltersKey, setPreviousFiltersKey] = useState(filtersKey);
  const pagination = paginateGroups(groups, standalone ? 1 : page, standalone ? Math.max(groups.length, 1) : pageSize);
  // State adjusted during render, as React recommends for values derived from props.
  if (standalone) {
    // Nothing to sync.
  } else if (previousFiltersKey !== filtersKey) {
    setPreviousFiltersKey(filtersKey);
    setPage(1);
  } else if (!isLoading && pagination.page !== page) {
    setPage(pagination.page);
  }
  return pagination;
}

function readSavedScroll(key: string | null) {
  if (!key) return null;
  const value = Number(readSession(key));
  return Number.isFinite(value) && value > 0 ? value : null;
}

/**
 * Scroll survives a visit to the pair page: it is saved per tab for the browser session and
 * restored once the rows are back. A different `viewKey` (page, page size, filter, sort) starts
 * from the top. `tab` null: nothing is saved (standalone table).
 */
export function useSavedScroll(tab: "funding" | "futures" | null, viewKey: string) {
  const scrollRef = useRef<HTMLDivElement>(null);
  const key = tab ? `${STORAGE_KEYS.arbitrageScrollPrefix}.${tab}` : null;
  const pendingScroll = useRef(readSavedScroll(key));
  const shownViewKey = useRef<string | null>(null);
  useLayoutEffect(() => {
    const element = scrollRef.current;
    if (!element || !key) return;
    if (shownViewKey.current !== null && shownViewKey.current !== viewKey) {
      pendingScroll.current = null;
      element.scrollTop = 0;
    } else if (pendingScroll.current !== null && element.scrollHeight > element.clientHeight) {
      element.scrollTop = pendingScroll.current;
      pendingScroll.current = null;
    }
    shownViewKey.current = viewKey;
  });
  const onScroll = key
    ? (event: React.UIEvent<HTMLDivElement>) => writeSession(key, String(Math.round(event.currentTarget.scrollTop)))
    : undefined;
  return { scrollRef, onScroll };
}
