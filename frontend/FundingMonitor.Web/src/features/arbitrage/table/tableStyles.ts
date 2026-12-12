import { formatPercent } from "../../../shared/lib/format";

/** Line between pairs. */
export const cellBorder = { borderColor: "var(--tg-border)" };
/** Between the short and long rows of one pair: barely visible, so pairs read as units. */
export const innerBorder = { borderColor: "color-mix(in srgb, var(--tg-border) 35%, transparent)" };
export type CellBorder = typeof cellBorder;

export const QUIET_TEXT = { color: "var(--tg-text-tertiary)" };

export function formatFundingRate(percent: number) {
  return formatPercent(percent, { minimumFractionDigits: 4, maximumFractionDigits: 4 });
}

export function signedPercent(value: number, digits = 2) {
  return `${value > 0 ? "+" : ""}${formatPercent(value, { minimumFractionDigits: digits, maximumFractionDigits: digits })}`;
}

/** Green for a gain, red for a loss, quiet for none. */
export function moneyColor(value: number | null | undefined) {
  return value == null || value === 0 ? "var(--tg-text-tertiary)"
    : value > 0 ? "var(--tg-positive)" : "var(--tg-negative)";
}
