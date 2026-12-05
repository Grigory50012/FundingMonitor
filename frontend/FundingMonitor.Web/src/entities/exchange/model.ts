import type { ExchangeType } from "../../types";

export const EXCHANGES: ExchangeType[] = ["Binance", "Bybit", "OKX"];

export const EXCHANGE_COLORS: Record<ExchangeType, string> = {
  Binance: "#F1C40F",
  Bybit: "#E67E22",
  OKX: "#FFFFFF",
};

export type ExchangeTone = {
  backgroundColor: string;
  color: string;
};

export function getExchangeTone(exchange: string): ExchangeTone {
  if (Object.hasOwn(EXCHANGE_COLORS, exchange)) {
    const color = EXCHANGE_COLORS[exchange as ExchangeType];
    return { backgroundColor: `color-mix(in srgb, ${color} 15%, transparent)`, color };
  }

  return {
    backgroundColor: "var(--tg-bg-tertiary)",
    color: "var(--tg-text-secondary)",
  };
}
