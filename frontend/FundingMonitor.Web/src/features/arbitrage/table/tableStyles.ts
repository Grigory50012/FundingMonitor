import { formatPercent } from "../../../shared/lib/format";

/** Line between pairs. */
export const cellBorder = { borderColor: "var(--tg-border)" };
/** Between the short and long rows of one pair: barely visible, so pairs read as units. */
export const innerBorder = { borderColor: "color-mix(in srgb, var(--tg-border) 35%, transparent)" };
/** Between pairs of one expanded coin: softer than between coins, so the group reads as one block. */
export const groupBorder = { borderColor: "color-mix(in srgb, var(--tg-border) 60%, transparent)" };
/**
 * Bar down the left of the symbol cell. With `joined` the background, unlike an inset shadow,
 * also covers the bottom border, so the bars of an expanded coin's pairs join into one line;
 * the last pair stops above its line and leaves a gap before the next coin.
 */
export function symbolBar(color: string, width: number, joined = false) {
  return {
    backgroundImage: `linear-gradient(${color}, ${color})`,
    backgroundSize: `${width}px 100%`,
    backgroundRepeat: "no-repeat",
    backgroundOrigin: joined ? "border-box" : "padding-box",
  };
}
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
