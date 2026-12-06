import type { ExchangeType } from "../../types";

export type HistoryDirection = { short: string; long: string } | null;

export const HISTORY_ROLE_COLORS = {
  short: "#FF8C42",
  long: "#9D8CFF",
} as const;

export function orderHistoryExchanges(exchanges: ExchangeType[], direction: HistoryDirection) {
  return [...exchanges].sort((a, b) => Number(b === direction?.short) - Number(a === direction?.short));
}

export function getHistorySeriesPresentation(exchange: ExchangeType, direction: HistoryDirection) {
  if (exchange === direction?.long) {
    return { label: `Long · ${exchange}`, color: HISTORY_ROLE_COLORS.long };
  }
  if (exchange === direction?.short) {
    return { label: `Short · ${exchange}`, color: HISTORY_ROLE_COLORS.short };
  }
  return { label: exchange, color: "var(--tg-text-secondary)" };
}
