import type React from "react";
import { formatPercent } from "../../../shared/lib/format";
import type { PriceFormat } from "../../../shared/lib/priceFormat";
import type { FundingArbitrageDto } from "../../../types";
import { getLeg, isFundingRow, type ArbitrageRow } from "../arbitrageRowModel";
import { aprBreakdown, calcFundingRate, orientShortFirst } from "../arbitrageTableModel";
import { ExchangeCell, FundingCells, PriceCell } from "./LegCells";
import { AprValue, DailyIncome, HistoryApr, PriceSpread } from "./PairCells";
import { PairSignals } from "./PairSignals";
import { cellBorder, formatFundingRate, innerBorder, signedPercent } from "./tableStyles";

const DEFAULT_PRICE_FORMAT: PriceFormat = { fractionDigits: 2, compact: false };

/** Breakdown of the pair's APR for the tooltip; the row must be short-first. */
function aprTitle(row: FundingArbitrageDto) {
  const breakdown = aprBreakdown(
    { exchange: row.exchangeA, rate: row.fundingRateA, payments: row.paymentsA, apr: row.aprA },
    { exchange: row.exchangeB, rate: row.fundingRateB, payments: row.paymentsB, apr: row.aprB },
  );
  const leg = (role: string, value: typeof breakdown.short) =>
    `${role} ${value.exchange}: ${formatFundingRate(calcFundingRate(value.rate))} × ${value.payments} вып./день × 365 → ` +
    `${value.receives ? "получает" : "платит"} ${formatPercent(Math.abs(value.effect))} годовых`;
  return [
    leg("Short", breakdown.short),
    leg("Long", breakdown.long),
    "",
    `Итого: ${signedPercent(breakdown.total)} APR ≈ ${signedPercent(breakdown.daily, 3)} в сутки`,
    "При текущих ставках, без комиссий и спреда цены",
  ].join("\n");
}

/**
 * The two table rows of one pair: Short first, then Long. Pair-wide cells (symbol, spread, APR)
 * span both rows. One tbody per pair, so hover and selection colour both of its rows.
 */
export function PairRows({ row, symbolCell, priceFormats, now, selected, onClick, showHistoryApr = true }: {
  row: ArbitrageRow;
  /** The pair page shows history APR in its own table under the chart. */
  showHistoryApr?: boolean;
  symbolCell: React.ReactNode;
  /** By exchange symbol for leg prices, by coin for the spread of one coin. */
  priceFormats: ReadonlyMap<string, PriceFormat>;
  now: number;
  selected: boolean;
  onClick?: (row: ArbitrageRow) => void;
}) {
  const view = orientShortFirst(row);
  const funding = isFundingRow(view) ? view : null;
  const title = funding ? aprTitle(funding) : undefined;
  const first = getLeg(view, "A");
  const second = getLeg(view, "B");
  const format = (symbol: string) => priceFormats.get(symbol) ?? DEFAULT_PRICE_FORMAT;
  const handleClick = () => onClick?.(row);
  return (
    <tbody
      className={`transition-colors ${selected ? "bg-[var(--tg-bg-tertiary)]" : "hover:bg-[color-mix(in_srgb,var(--tg-bg-tertiary)_50%,transparent)]"}`}
      aria-selected={selected || undefined}
    >
      <tr className="border-t cursor-pointer" onClick={handleClick} style={cellBorder}>
        <td className="px-4 py-3 text-center align-middle" rowSpan={2}
          style={selected ? { ...cellBorder, boxShadow: "inset 3px 0 0 var(--accent)" } : cellBorder}>
          {symbolCell}
          <PairSignals row={view} />
        </td>
        <ExchangeCell leg={first} coin={view.symbol} now={now} border={innerBorder} />
        <PriceCell leg={first} format={format(first.symbol)} border={innerBorder} />
        <td className="px-4 py-3 text-center align-middle" rowSpan={2} style={cellBorder}>
          <PriceSpread item={view} format={format(view.symbol)} />
        </td>
        <FundingCells leg={first} now={now} border={innerBorder} />
        {funding && (
          <td className="px-4 py-3 text-center align-middle" rowSpan={2} style={cellBorder} title={title}>
            <DailyIncome row={funding} />
          </td>
        )}
        <td className="px-4 py-3 text-center panel-value align-middle" rowSpan={2} style={cellBorder} title={title}>
          <AprValue row={view} />
        </td>
        {funding && showHistoryApr && (
          <td className="px-2 py-3 text-center align-middle" rowSpan={2} style={cellBorder}>
            <HistoryApr row={funding} />
          </td>
        )}
      </tr>
      <tr className="border-t cursor-pointer" onClick={handleClick} style={cellBorder}>
        <ExchangeCell leg={second} coin={view.symbol} now={now} />
        <PriceCell leg={second} format={format(second.symbol)} />
        <FundingCells leg={second} now={now} />
      </tr>
    </tbody>
  );
}
