import type { components } from "../src/types/generated/api";

type Schemas = components["schemas"];
export type FundingRow = Schemas["FundingArbitrageDto"];
export type FuturesRow = Schemas["FuturesArbitrageDto"];
export type Position = Schemas["PositionDto"];
export type SavePosition = Schemas["SavePositionRequest"];
type Payment = Schemas["HistoricalFundingRateDto"];
type Book = Schemas["OrderBookDto"];

/** The moment every test runs at: 13:30 in Moscow, the time zone of the browser. */
export const NOW = new Date("2026-12-26T10:30:00Z");
const NEXT_PAYMENT = "2026-12-26T16:00:00Z";

type Quote = { symbol: string; multiplier: number; bid: number; ask: number; mark: number; rate: number };

/** Round prices, so the expected values of the tests can be checked by hand. */
const QUOTES: Record<string, Record<string, Quote>> = {
  "ETH-USDT": {
    Binance: { symbol: "ETH-USDT", multiplier: 1, bid: 1999, ask: 2000, mark: 2000, rate: 0.0001 },
    Bybit: { symbol: "ETH-USDT", multiplier: 1, bid: 2010, ask: 2011, mark: 2009, rate: 0.0003 },
    OKX: { symbol: "ETH-USDT", multiplier: 1, bid: 2003, ask: 2004, mark: 2003, rate: 0.0002 },
  },
  "PEPE-USDT": {
    Binance: { symbol: "1000PEPE-USDT", multiplier: 1000, bid: 0.01, ask: 0.01001, mark: 0.01, rate: 0.001 },
    OKX: { symbol: "PEPE-USDT", multiplier: 1, bid: 0.00000998, ask: 0.00000999, mark: 0.00000999, rate: 0.0002 },
  },
};

/** Every contract here pays each 8 hours. */
const apr = (rate: number) => rate * 3 * 365 * 100;

/** A row as the API builds it: A and B in alphabetical order, whichever of them is short. */
export function fundingRow(symbol: string, short: string, long: string): FundingRow {
  const [exchangeA, exchangeB] = [short, long].sort();
  const [a, b] = [QUOTES[symbol][exchangeA], QUOTES[symbol][exchangeB]];
  const [s, l] = [QUOTES[symbol][short], QUOTES[symbol][long]];
  const [bid, ask] = [s.bid / s.multiplier, l.ask / l.multiplier];
  return {
    symbol, exchangeA, exchangeB, symbolA: a.symbol, symbolB: b.symbol, multiplierA: a.multiplier, multiplierB: b.multiplier,
    bidPriceA: a.bid, askPriceA: a.ask, bidPriceB: b.bid, askPriceB: b.ask, markPriceA: a.mark, markPriceB: b.mark,
    priceSpread: bid - ask, priceSpreadPercent: 100 * (bid - ask) / ((bid + ask) / 2),
    fundingRateA: a.rate, fundingRateB: b.rate, aprA: apr(a.rate), aprB: apr(b.rate), aprSpread: apr(s.rate) - apr(l.rate),
    fundingIntervalHoursA: 8, fundingIntervalHoursB: 8, paymentsA: 3, paymentsB: 3,
    shortExchange: short, longExchange: long, exchangeAUrl: "https://example.com/a", exchangeBUrl: "https://example.com/b",
    nextFundingTimeA: NEXT_PAYMENT, nextFundingTimeB: NEXT_PAYMENT,
    spreadApr1d: 20, spreadApr3d: 18, spreadApr7d: 15, positiveShare7d: 100, positiveStreakDays: 7, historyDays: 7,
    lastSeenOnUtcA: NOW.toISOString(), lastSeenOnUtcB: NOW.toISOString(),
    volume24hUsdA: 12_300_000, volume24hUsdB: 850_000, openInterestUsdA: 4_000_000, openInterestUsdB: 2_000_000,
    fundingRateHeldA: false, fundingRateHeldB: false, assetType: "crypto",
  };
}

export const FUNDING_ROWS: FundingRow[] = [
  fundingRow("PEPE-USDT", "Binance", "OKX"),
  fundingRow("ETH-USDT", "Bybit", "Binance"),
  fundingRow("ETH-USDT", "Bybit", "OKX"),
];

const futures = fundingRow("ETH-USDT", "Bybit", "Binance");
export const FUTURES_ROWS: FuturesRow[] = [{
  symbol: futures.symbol, exchangeA: futures.exchangeA, exchangeB: futures.exchangeB, symbolA: futures.symbolA, symbolB: futures.symbolB,
  multiplierA: 1, multiplierB: 1, bidPriceA: futures.bidPriceA, askPriceA: futures.askPriceA, bidPriceB: futures.bidPriceB, askPriceB: futures.askPriceB,
  priceSpread: futures.priceSpread, priceSpreadPercent: futures.priceSpreadPercent, aprSpread: futures.aprSpread,
  shortExchange: futures.shortExchange, longExchange: futures.longExchange, exchangeAUrl: futures.exchangeAUrl, exchangeBUrl: futures.exchangeBUrl,
  assetType: "crypto",
}];

/** One coin at the best price and ten more 2 $ worse, so two coins fill 1 $ off the best price on average. */
export function orderBook(exchange: string, symbol: string): Book {
  const { bid, ask } = QUOTES[symbol][exchange];
  return {
    exchange, symbol, observedOnUtc: NOW.toISOString(),
    bids: [{ price: bid, quantity: 1 }, { price: bid - 2, quantity: 10 }],
    asks: [{ price: ask, quantity: 1 }, { price: ask + 2, quantity: 10 }],
  };
}

/** 31 days of payments at today's rate, so the APR of every period equals the current one. */
export function history(symbol: string, exchange: string): Payment[] {
  const { symbol: listed, rate } = QUOTES[symbol][exchange];
  const last = Date.parse("2026-12-26T08:00:00Z");
  return Array.from({ length: 31 * 3 }, (_, index) => ({
    exchange, symbol: listed, fundingRate: rate, isSpecial: false,
    fundingTime: new Date(last - index * 8 * 3_600_000).toISOString(),
  }));
}

/** Two coins on each leg, entered at 2050 (short) and 2040 (long). */
export const ETH_POSITION: Position = {
  id: "11111111-1111-1111-1111-111111111111", symbol: "ETH-USDT",
  shortExchange: "Bybit", shortSymbol: "ETH-USDT", longExchange: "Binance", longSymbol: "ETH-USDT",
  shortQuantity: 2, longQuantity: 2, shortEntryPrice: 2050, longEntryPrice: 2040,
  openedAtUtc: "2026-12-25T09:00:00Z", closedAtUtc: null, note: null,
};
