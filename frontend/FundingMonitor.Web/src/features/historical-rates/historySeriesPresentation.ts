import { EXCHANGE_COLORS } from "../../entities/exchange/model";
import type { ExchangeType } from "../../types";

export type HistoryDirection = { short: string; long: string } | null;

export function getHistorySeriesPresentation(exchange: ExchangeType, direction: HistoryDirection) {
  if (exchange === direction?.long) {
    return { label: `Long · ${exchange}`, color: "var(--tg-positive)" };
  }
  if (exchange === direction?.short) {
    return { label: `Short · ${exchange}`, color: "var(--tg-negative)" };
  }
  return { label: exchange, color: EXCHANGE_COLORS[exchange] };
}
