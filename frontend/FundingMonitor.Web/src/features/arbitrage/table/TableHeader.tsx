import type React from "react";
import type { SortColumn, SortConfig, SortDirection } from "../arbitrageSortModel";
import { zoneLabel } from "../arbitrageTableModel";

/** Column widths in %, fixed so live values never shift the columns. */
const COLUMN_WIDTHS = {
  futures: [16, 29, 21, 21, 13],
  /** The pair panel: funding without «APR 3д». */
  standalone: [12, 17, 12, 13, 14, 10, 10, 12],
  funding: [11, 15, 11, 12, 12, 9, 9, 10, 11],
};

const headerClass = "px-4 py-3 text-center font-medium border-b sticky top-0 z-20";
const headerStyle = {
  position: "sticky" as const,
  top: 0,
  backgroundColor: "var(--tg-bg-secondary)",
  color: "var(--tg-text-secondary)",
  borderColor: "var(--tg-border)",
};

function SortIcon({ active, direction }: { active: boolean; direction: SortDirection }) {
  if (!active || !direction) {
    return (
      <svg className="w-4 h-4 text-gray-600" fill="none" stroke="currentColor" viewBox="0 0 24 24">
        <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={2} d="M7 16V4m0 0L3 8m4-4l4 4m6 0v12m0 0l4-4m-4 4l-4-4" />
      </svg>
    );
  }
  return (
    <svg className="w-4 h-4 text-[var(--accent)]" fill="none" stroke="currentColor" viewBox="0 0 24 24">
      <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={2} d={direction === "asc" ? "M5 15l7-7 7 7" : "M19 9l-7 7-7-7"} />
    </svg>
  );
}

export function TableColumns({ futures, standalone }: { futures: boolean; standalone: boolean }) {
  const widths = futures ? COLUMN_WIDTHS.futures : standalone ? COLUMN_WIDTHS.standalone : COLUMN_WIDTHS.funding;
  return <colgroup>{widths.map((width, index) => <col key={index} style={{ width: width + "%" }} />)}</colgroup>;
}

/** Sticky header; the standalone pair panel has nothing to sort. */
export function TableHeader({ futures, standalone, symbolHeader, sort, onSort, now }: {
  futures: boolean;
  standalone: boolean;
  symbolHeader?: React.ReactNode;
  sort: SortConfig;
  onSort: (column: SortColumn) => void;
  now: number;
}) {
  const ariaSort = (column: SortColumn) => standalone ? undefined : sort.column === column
    ? sort.direction === "desc" ? "descending" : sort.direction === "asc" ? "ascending" : "none"
    : undefined;
  const sortIcon = (column: SortColumn) =>
    !standalone && <SortIcon active={sort.column === column} direction={sort.direction} />;

  return (
    <thead style={{ backgroundColor: "var(--tg-bg-secondary)" }}>
      <tr>
        <th className={headerClass} style={headerStyle}>{symbolHeader ?? "Символ"}</th>
        <th className={headerClass} style={headerStyle}>Биржи</th>
        <th className={headerClass} style={headerStyle}>
          <span title="Short — bid (цена продажи), Long — ask (цена покупки)">Цена в стакане</span>
        </th>
        <th className={`${headerClass} ${standalone ? "" : "cursor-pointer"} transition-colors`} style={headerStyle}
          aria-sort={ariaSort("priceSpreadPercent")} onClick={() => onSort("priceSpreadPercent")}>
          <div className="flex items-center justify-center gap-2">
            <span title="Bid шорта − Ask лонга. Плюс — вход по выгодной цене">Спред цены</span>
            {sortIcon("priceSpreadPercent")}
          </div>
        </th>
        {!futures && <>
          <th className={headerClass} style={headerStyle}>
            <span title="Зелёная — позиция получает фандинг, красная — платит">Ставка финансирования</span>
          </th>
          <th className={headerClass} style={headerStyle}>
            <span title="Время ближайшей выплаты в часовом поясе браузера">Время выплат</span>
            <p className="panel-caption font-normal" style={{ color: "var(--tg-text-tertiary)" }}>{zoneLabel(new Date(now))}</p>
          </th>
          <th className={headerClass} style={headerStyle}>
            <span title="Фандинг пары за сутки при текущих ставках, % от размера позиции (APR / 365). Сравним при разных интервалах выплат">
              Доход в сутки
            </span>
          </th>
        </>}
        <th
          scope="col"
          aria-sort={ariaSort("aprSpread")}
          className="px-4 py-3 text-center font-semibold border-b sticky top-0 z-20"
          style={{ backgroundColor: "var(--tg-bg-secondary)", borderColor: "var(--tg-border)" }}
        >
          <button type="button" className="mx-auto flex items-center gap-2" onClick={() => onSort("aprSpread")}>
            {futures ? "APR фандинга" : "APR"}
            {sortIcon("aprSpread")}
          </button>
        </th>
        {!futures && !standalone && (
          <th
            scope="col"
            aria-sort={ariaSort("spreadApr3d")}
            className={`${headerClass} px-2`}
            style={headerStyle}
          >
            <button type="button" className="mx-auto flex items-center gap-2" onClick={() => onSort("spreadApr3d")}
              title="Спред APR по прошлым выплатам за 3 дня (под ним 1 и 7 дней) и доля времени за неделю, когда спред был в плюсе. Показывает, держится ли выгода или это минутный всплеск">
              APR 3д
              {sortIcon("spreadApr3d")}
            </button>
          </th>
        )}
      </tr>
    </thead>
  );
}
