import type { ExchangeType } from "../../types";

/** Exchanges a pair address may name. */
export const PAIR_EXCHANGES: readonly string[] = ["Binance", "Bybit", "OKX"] satisfies ExchangeType[];

/** A pair is a coin and two exchanges; Short/Long is live and comes from the row. */
export type PairKey = { symbol: string; exchangeA: string; exchangeB: string };

/** Legs remembered when the pair is opened from the table, for history while the pair has no live row. */
export type PairLeg = { exchange: string; symbol?: string; url?: string; intervalHours?: number | null };
export type PairRouteState = { legs?: PairLeg[]; short?: string; long?: string };

export const PAIR_TABS = ["funding", "futures"] as const;
export type PairTab = (typeof PAIR_TABS)[number];

export function parseTab(value: string | null): PairTab {
  return value === "futures" ? "futures" : "funding";
}

/** Path of the pair analysis page, e.g. /pair/FIGHT-USDT/Binance/Bybit?tab=futures. */
export function pairPath(pair: PairKey, tab: PairTab = "funding"): string {
  const parts = [pair.symbol, pair.exchangeA, pair.exchangeB].map(encodeURIComponent).join("/");
  return `/pair/${parts}${tab === "futures" ? "?tab=futures" : ""}`;
}

/** Path of the main page with the given table tab. */
export function arbitragePath(tab: PairTab): string {
  return tab === "futures" ? "/?tab=futures" : "/";
}

/** FIGHT and fight-usdt both mean FIGHT-USDT. */
export function normalizePairSymbol(symbol: string): string {
  const upper = symbol.trim().toUpperCase();
  return !upper || upper.includes("-") ? upper : `${upper}-USDT`;
}

const same = (a: string, b: string) => a.trim().toUpperCase() === b.trim().toUpperCase();

/** The pair from the address; exchanges are matched case-insensitively against the known ones. */
export function parsePairParams(params: { symbol?: string; exchangeA?: string; exchangeB?: string }) {
  const known = (name: string | undefined) => PAIR_EXCHANGES.find((exchange) => name != null && same(name, exchange)) ?? "";
  const pair: PairKey = {
    symbol: normalizePairSymbol(params.symbol ?? ""),
    exchangeA: known(params.exchangeA),
    exchangeB: known(params.exchangeB),
  };
  const valid = Boolean(pair.symbol && pair.exchangeA && pair.exchangeB && pair.exchangeA !== pair.exchangeB);
  return { pair, valid };
}

/** The row of the pair, whichever exchange the API lists first. */
export function findPairRow<T extends PairKey>(rows: readonly T[], pair: PairKey): T | undefined {
  const symbol = normalizePairSymbol(pair.symbol);
  return rows.find((row) => same(row.symbol, symbol) && (
    (same(row.exchangeA, pair.exchangeA) && same(row.exchangeB, pair.exchangeB)) ||
    (same(row.exchangeA, pair.exchangeB) && same(row.exchangeB, pair.exchangeA))));
}

/** Route state is user-controlled history state: keep only well-formed legs. */
export function readPairRouteState(value: unknown): PairRouteState {
  if (!value || typeof value !== "object") return {};
  const state = value as Record<string, unknown>;
  const text = (item: unknown) => typeof item === "string" && item ? item : undefined;
  const legs = Array.isArray(state.legs) ? state.legs.flatMap((leg): PairLeg[] => {
    if (!leg || typeof leg !== "object") return [];
    const item = leg as Record<string, unknown>;
    const exchange = text(item.exchange);
    if (!exchange) return [];
    return [{
      exchange,
      symbol: text(item.symbol),
      url: text(item.url),
      intervalHours: typeof item.intervalHours === "number" ? item.intervalHours : null,
    }];
  }) : undefined;
  return { legs, short: text(state.short), long: text(state.long) };
}
