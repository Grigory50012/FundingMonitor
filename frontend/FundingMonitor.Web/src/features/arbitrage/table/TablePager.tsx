const arrowClass = "flex size-6 items-center justify-center rounded-md text-base leading-none hover:bg-[var(--tg-bg-tertiary)] hover:text-[var(--tg-text)] disabled:pointer-events-none disabled:opacity-30";

/** Quiet footer: count on the left, page size and arrows on the right; arrows only when there is more than one page. */
export function TablePager({ start, end, total, page, pageCount, pageSize, pageSizes, onPageChange, onPageSizeChange }: {
  start: number;
  end: number;
  total: number;
  page: number;
  pageCount: number;
  pageSize: number;
  pageSizes: readonly number[];
  onPageChange: (page: number) => void;
  onPageSizeChange: (size: number) => void;
}) {
  return (
    <nav aria-label="Страницы арбитражных возможностей" className="mt-2 flex items-center justify-between gap-3 pt-1 text-xs tabular-nums text-[var(--tg-text-tertiary)]">
      <span>{start}–{end} из {total}</span>
      <div className="flex items-center gap-3">
        <label className="relative flex cursor-pointer items-center gap-0.5 rounded-md px-1.5 py-1 hover:bg-[var(--tg-bg-tertiary)] hover:text-[var(--tg-text-secondary)]"
          title="Монет на странице">
          <span>по {pageSize}</span>
          <svg aria-hidden="true" className="size-3" fill="none" stroke="currentColor" viewBox="0 0 24 24">
            <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={2} d="M19 9l-7 7-7-7" />
          </svg>
          {/* Native select over the label: keyboard and screen readers work as usual. */}
          <select
            aria-label="Монет на странице"
            className="absolute inset-0 cursor-pointer opacity-0"
            value={pageSize}
            onChange={(event) => onPageSizeChange(Number(event.target.value))}
          >
            {pageSizes.map((size) => <option key={size} value={size}>{size}</option>)}
          </select>
        </label>
        {pageCount > 1 && (
          <div className="flex items-center">
            <button type="button" aria-label="Предыдущая страница" title="Предыдущая страница" className={arrowClass}
              disabled={page === 1} onClick={() => onPageChange(page - 1)}>‹</button>
            <span className="min-w-[3.5em] text-center text-[var(--tg-text-secondary)]" aria-live="polite">
              {page} / {pageCount}
            </span>
            <button type="button" aria-label="Следующая страница" title="Следующая страница" className={arrowClass}
              disabled={page === pageCount} onClick={() => onPageChange(page + 1)}>›</button>
          </div>
        )}
      </div>
    </nav>
  );
}
