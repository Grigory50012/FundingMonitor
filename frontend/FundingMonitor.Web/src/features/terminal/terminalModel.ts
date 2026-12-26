import { formatNumber } from "../../shared/lib/format";
import type { FundingArbitrageDto } from "../../types";
import type { PositionDraft } from "../positions/positionsModel";
/**
 * Entry calculator of the terminal: what a pair costs to enter and exit and how fast funding pays it back.
 * Pure functions (tested with node --test).
 */

/** The fields of a funding arbitrage row the calculator needs. */
export type CalculatorRow = {
  exchangeA: string;
  exchangeB: string;
  symbolA: string;
  symbolB: string;
  multiplierA: number;
  multiplierB: number;
  bidPriceA: number;
  askPriceA: number;
  bidPriceB: number;
  askPriceB: number;
  /** Fraction per payment (0.0001 = 0.01%). */
  fundingRateA: number;
  fundingRateB: number;
  fundingIntervalHoursA: number | null;
  fundingIntervalHoursB: number | null;
  nextFundingTimeA: string;
  nextFundingTimeB: string;
  shortExchange: string;
  /** Percent per year. */
  aprSpread: number;
  spreadApr3d?: number | null;
  spreadApr7d?: number | null;
};

export type CalculatorInput = {
  /** Position size of each leg, USDT. */
  sizeUsd: number;
  /** Coins per leg (whole coins, not contract units); when positive it sets the size instead of `sizeUsd`. */
  coins?: number;
  /** Taker fee per exchange, percent (0.05 = 0.05%). */
  takerFeePercent: Partial<Record<string, number>>;
  /** Order books by exchange; without one the leg is priced at the best bid/ask. */
  books?: Partial<Record<string, OrderBook>>;
};

/** One level: price and quantity per contract unit of the exchange symbol (1000PEPE). */
export type BookLevel = { price: number; quantity: number };
/** Bids from the best price down, asks from the best price up. */
export type OrderBook = { bids: BookLevel[]; asks: BookLevel[] };

/** Filling a quantity from one side of a book. */
export type Fill = {
  /** Average fill price per contract unit. */
  averagePrice: number;
  bestPrice: number;
  /** Price worse than the best one, share of it (0.001 = 0.1%); never negative. */
  slippage: number;
  slippageUsd: number;
  /** False when the levels read do not cover the quantity; the rest is priced at nothing. */
  enough: boolean;
  /** Value of all the levels read, USDT. */
  availableUsd: number;
  /** Levels the quantity reaches into. */
  levelsUsed: number;
};

export type CalculatorLeg = {
  role: "Short" | "Long";
  exchange: string;
  /** The exchange's own symbol (1000PEPE-USDT). */
  symbol: string;
  /** Coins per contract unit: 1000 for 1000PEPE. */
  multiplier: number;
  /** Entry price: bid for the short (sell), ask for the long (buy); per contract unit. */
  entryPrice: number;
  /** Quantity in contract units, as entered on the exchange. */
  quantity: number;
  notionalUsd: number;
  feePercent: number;
  entryFeeUsd: number;
  /** Funding of the next payment of this leg; plus — received. */
  nextPaymentUsd: number;
  nextFundingTime: number | null;
  /** Current payment interval of the exchange; null when unknown. */
  intervalHours: number | null;
  /** Funding of this leg per day at the current rate and its own notional; null without an interval. */
  dailyUsd: number | null;
  /** Entry from the book: the short sells into bids, the long buys from asks; null without a book. */
  entryFill: Fill | null;
  /** Exit from the same book now: the short buys back from asks, the long sells into bids. */
  exitFill: Fill | null;
};

export type Payback = {
  /** Funding per day, USDT. */
  dailyUsd: number;
  /** Hours until funding covers the costs; null when it never does. */
  hours: number | null;
};

export type CalculatorResult = {
  coins: number;
  /** Leg size in USDT: the input, or the coins at the average entry price per coin. */
  sizeUsd: number;
  legs: [CalculatorLeg, CalculatorLeg];
  /** Gain from the price spread at entry: short bid above long ask is a gain. */
  entrySpreadUsd: number;
  entryFeesUsd: number;
  /** Exit at the same prices and fees. */
  exitFeesUsd: number;
  /** Slippage beyond the best prices for the size, by the current books; null without books. */
  slippageUsd: { entry: number; exit: number } | null;
  /** A book does not cover a leg on entry or exit: slippage and costs are at least the values shown. */
  bookShortfall: boolean;
  /** Fees and slippage in and out minus the entry spread; assumes the price spread closes by the exit. */
  costUsd: number;
  /**
   * By current rates — the sum of both legs' payments per day, each on its own notional — and by the
   * spread APR of past payments over 3 and 7 days on the leg size (the API gives only the spread).
   */
  payback: { current: Payback; days3: Payback | null; days7: Payback | null };
};

const DEFAULT_FEE_PERCENT = 0.05;
/** Taker fees the terminals start with, % as typed in the fields; the user's own are saved in the browser. */
export const DEFAULT_TAKER_FEES: Record<string, string> = { Binance: "0,05", Bybit: "0,055", OKX: "0,05" };

function leg(row: CalculatorRow, side: "A" | "B") {
  return side === "A"
    ? { exchange: row.exchangeA, symbol: row.symbolA, multiplier: row.multiplierA, bid: row.bidPriceA, ask: row.askPriceA, rate: row.fundingRateA, next: row.nextFundingTimeA, interval: row.fundingIntervalHoursA }
    : { exchange: row.exchangeB, symbol: row.symbolB, multiplier: row.multiplierB, bid: row.bidPriceB, ask: row.askPriceB, rate: row.fundingRateB, next: row.nextFundingTimeB, interval: row.fundingIntervalHoursB };
}

function payback(dailyUsd: number, costUsd: number): Payback {
  if (costUsd <= 0) return { dailyUsd, hours: 0 };
  return { dailyUsd, hours: dailyUsd > 0 ? costUsd / dailyUsd * 24 : null };
}

/** Walks one side of a book until the quantity is filled; null for an empty side or quantity. */
export function fillPrice(levels: BookLevel[], quantity: number): Fill | null {
  if (!(quantity > 0) || levels.length === 0) return null;
  const bestPrice = levels[0].price;
  let left = quantity;
  let filled = 0;
  let value = 0;
  let levelsUsed = 0;
  for (const level of levels) {
    if (left <= 0) break;
    const take = Math.min(left, level.quantity);
    filled += take;
    value += take * level.price;
    left -= take;
    levelsUsed += 1;
  }
  const averagePrice = value / filled;
  const slippage = Math.abs(averagePrice - bestPrice) / bestPrice;
  return {
    averagePrice,
    bestPrice,
    slippage,
    slippageUsd: Math.abs(averagePrice - bestPrice) * filled,
    // Rounding of the quantities must not report a covered size as a shortfall.
    enough: left <= quantity * 1e-9,
    availableUsd: levels.reduce((sum, level) => sum + level.price * level.quantity, 0),
    levelsUsed,
  };
}

/**
 * Both legs hold the same number of coins, so the hedge is exact; the size in USDT sets the coins at
 * the average entry price per coin, or the coins are given and set the size. Null when the size or
 * the prices are not usable.
 */
export function calculateEntry(row: CalculatorRow, input: CalculatorInput): CalculatorResult | null {
  const shortSide = row.shortExchange === row.exchangeB ? "B" : "A";
  const short = leg(row, shortSide);
  const long = leg(row, shortSide === "A" ? "B" : "A");
  const shortCoinPrice = short.bid / short.multiplier;
  const longCoinPrice = long.ask / long.multiplier;
  if (!(shortCoinPrice > 0) || !(longCoinPrice > 0)) return null;
  const averageCoinPrice = (shortCoinPrice + longCoinPrice) / 2;
  const byCoins = input.coins != null && input.coins > 0;
  const sizeUsd = byCoins ? input.coins! * averageCoinPrice : input.sizeUsd;
  if (!(sizeUsd > 0)) return null;

  const coins = byCoins ? input.coins! : sizeUsd / averageCoinPrice;
  const build = (role: "Short" | "Long", source: ReturnType<typeof leg>): CalculatorLeg => {
    const entryPrice = role === "Short" ? source.bid : source.ask;
    const quantity = coins / source.multiplier;
    const notionalUsd = quantity * entryPrice;
    const feePercent = input.takerFeePercent[source.exchange] ?? DEFAULT_FEE_PERCENT;
    const next = Date.parse(source.next);
    const book = input.books?.[source.exchange];
    // A positive rate is paid by longs to shorts.
    const nextPaymentUsd = (role === "Short" ? 1 : -1) * source.rate * notionalUsd;
    const intervalHours = source.interval != null && source.interval > 0 ? source.interval : null;
    return {
      role,
      exchange: source.exchange,
      symbol: source.symbol,
      multiplier: source.multiplier,
      entryPrice,
      quantity,
      notionalUsd,
      feePercent,
      entryFeeUsd: notionalUsd * feePercent / 100,
      nextPaymentUsd,
      nextFundingTime: Number.isFinite(next) ? next : null,
      intervalHours,
      dailyUsd: intervalHours == null ? null : nextPaymentUsd * 24 / intervalHours,
      entryFill: book ? fillPrice(role === "Short" ? book.bids : book.asks, quantity) : null,
      exitFill: book ? fillPrice(role === "Short" ? book.asks : book.bids, quantity) : null,
    };
  };
  const legs: [CalculatorLeg, CalculatorLeg] = [build("Short", short), build("Long", long)];

  const entrySpreadUsd = coins * (shortCoinPrice - longCoinPrice);
  const entryFeesUsd = legs[0].entryFeeUsd + legs[1].entryFeeUsd;
  const exitFeesUsd = entryFeesUsd;
  const withBook = legs.filter((item) => item.entryFill || item.exitFill);
  const slippageUsd = withBook.length === 0 ? null : {
    entry: withBook.reduce((sum, item) => sum + (item.entryFill?.slippageUsd ?? 0), 0),
    exit: withBook.reduce((sum, item) => sum + (item.exitFill?.slippageUsd ?? 0), 0),
  };
  const costUsd = entryFeesUsd + exitFeesUsd - entrySpreadUsd + (slippageUsd ? slippageUsd.entry + slippageUsd.exit : 0);

  // The legs hold the same coins at different prices, so their notionals differ: each leg's
  // payments use its own. Without an interval, fall back to the pair APR on the leg size.
  const [shortDaily, longDaily] = [legs[0].dailyUsd, legs[1].dailyUsd];
  const currentDaily = shortDaily != null && longDaily != null ? shortDaily + longDaily : sizeUsd * row.aprSpread / 365 / 100;
  const history = (apr: number | null | undefined) => apr == null ? null : payback(sizeUsd * apr / 365 / 100, costUsd);
  return {
    coins,
    sizeUsd,
    legs,
    entrySpreadUsd,
    entryFeesUsd,
    exitFeesUsd,
    slippageUsd,
    bookShortfall: legs.some((item) => item.entryFill?.enough === false || item.exitFill?.enough === false),
    costUsd,
    payback: {
      current: payback(currentDaily, costUsd),
      days3: history(row.spreadApr3d),
      days7: history(row.spreadApr7d),
    },
  };
}

/** Payback counted in funding payments: the payment after which the costs are covered. */
export type PaymentPayback = { payments: number; at: number };

/**
 * Walks both legs' payment schedules at the current rates, adding payments in time order (both legs
 * paying at once is one payment), to the payment after which their sum covers the costs for good.
 * Not the first time it does: when one leg pays often and against the position, a joint payment can
 * cover the costs and the next payment of that leg takes it back below. Unlike hours from the daily
 * income, it changes only when the costs cross a payment, so it does not jitter with the books.
 * Undefined when a leg has no schedule; null when it does not pay back within the horizon.
 */
export function paybackByPayments(legs: readonly CalculatorLeg[], costUsd: number, now: number, horizonHours = 24 * 365): PaymentPayback | null | undefined {
  if (legs.some((item) => item.nextFundingTime == null || item.intervalHours == null)) return undefined;
  if (costUsd <= 0) return { payments: 0, at: now };
  const end = now + horizonHours * 3_600_000;
  const events = new Map<number, number>();
  for (const item of legs) {
    const step = item.intervalHours! * 3_600_000;
    let at = item.nextFundingTime!;
    if (at <= now) at += (Math.floor((now - at) / step) + 1) * step;
    // Exchanges pay a few ms apart (Binance); a payment is keyed to the second.
    for (; at <= end; at += step) {
      const key = Math.round(at / 1000) * 1000;
      events.set(key, (events.get(key) ?? 0) + item.nextPaymentUsd);
    }
  }
  // Array.from, not spread: the tests transpile to ES5, where spreading a Map iterator gives nothing.
  const times = Array.from(events.keys()).sort((a, b) => a - b);
  let sum = 0;
  let covered = -1;
  times.forEach((at, index) => {
    sum += events.get(at)!;
    if (sum < costUsd) covered = -1;
    else if (covered < 0) covered = index;
  });
  return covered < 0 ? null : { payments: covered + 1, at: times[covered] };
}

/** "1 выплата", "3 выплаты", "5 выплат". */
export function formatPayments(count: number): string {
  const tens = count % 100;
  const ones = count % 10;
  const word = tens >= 11 && tens <= 14 ? "выплат" : ones === 1 ? "выплата" : ones >= 2 && ones <= 4 ? "выплаты" : "выплат";
  return `${count} ${word}`;
}

/** Coin name of a USDT contract: "1000PEPE-USDT" with multiplier 1000 is PEPE. */
export function coinName(symbol: string, multiplier: number): string {
  const base = symbol.replace(/-USDT$/, "");
  return multiplier !== 1 ? base.replace(/^\d+/, "") || base : base;
}

/** Parses a user-typed amount: "1000", "1 000", "1000,5"; undefined when it is not a positive number. */
export function parseAmount(value: string): number | undefined {
  const normalized = value.replace(/\s/g, "").replace(",", ".");
  if (!/^(\d+(\.\d*)?|\.\d+)$/.test(normalized)) return undefined;
  const parsed = Number(normalized);
  return Number.isFinite(parsed) && parsed > 0 ? parsed : undefined;
}

/** Leverage the exchanges offer: 1–125. */
const isLeverageAllowed = (leverage: number) => leverage >= 1 && leverage <= 125;

/** The typed leverage is a mistake; an empty field is not, it is just not filled in yet. */
export function isLeverageInvalid(value: string): boolean {
  return value.trim() !== "" && !isLeverageAllowed(parseAmount(value) ?? 0);
}

/** «11 ч», «2,5 д»; null — «не окупается». */
export function formatPayback(hours: number | null): string {
  if (hours == null) return "не окупается";
  if (hours < 1) return "< 1 ч";
  if (hours < 48) return `${Math.round(hours)} ч`;
  const days = hours / 24;
  return `${days < 10 ? days.toFixed(1).replace(".", ",") : Math.round(days)} д`;
}

export type ProtectionOptions = {
  leverage: number;
  /** Maintenance margin rate; 1% is above the first tier of most coins, so the estimate errs towards safety. */
  maintenanceRate?: number;
  /** Share of the way from entry to liquidation where the stop loss sits. */
  stopShare?: number;
  /** How much farther than the stop the other leg's take profit sits, share of price. */
  takeProfitGap?: number;
};

/** Paired orders for one direction of the price: the leg in danger stops first, the other takes profit just after. */
export type ProtectionPair = {
  /** Stop loss of the leg moving towards liquidation, per its contract unit. */
  stop: { exchange: string; role: "Short" | "Long"; price: number };
  /** Take profit of the other leg, a bit farther, so the leg in danger closes first. */
  takeProfit: { exchange: string; role: "Short" | "Long"; price: number };
  /** Price move to the stop, share of entry: positive — up. */
  move: number;
};

export type ProtectionResult = {
  leverage: number;
  /** Margin of each leg, USDT. */
  marginPerLegUsd: number[];
  totalMarginUsd: number;
  /** Isolated-margin liquidation price per leg (per contract unit) and the move to it, share of entry. */
  liquidation: { exchange: string; role: "Short" | "Long"; price: number; move: number }[];
  /** Price up: the short is in danger. Price down: the long. */
  up: ProtectionPair;
  down: ProtectionPair;
};

/**
 * Approximate isolated-margin liquidation and paired TP/SL for the legs of an entry:
 * a short is liquidated at entry × (1 + 1/L − mmr), a long at entry × (1 − 1/L + mmr).
 * Cross margin moves liquidation farther with the account balance, so this is the cautious case.
 */
export function calculateProtection(entry: CalculatorResult, options: ProtectionOptions): ProtectionResult | null {
  const { leverage, maintenanceRate = 0.01, stopShare = 0.8, takeProfitGap = 0.01 } = options;
  if (!isLeverageAllowed(leverage)) return null;
  const [short, long] = entry.legs;
  const liquidationMove = (role: "Short" | "Long") => {
    const move = Math.max(1 / leverage - maintenanceRate, 0);
    return role === "Short" ? move : -move;
  };
  const liquidation = entry.legs.map((leg) => {
    const move = liquidationMove(leg.role);
    return { exchange: leg.exchange, role: leg.role, price: leg.entryPrice * (1 + move), move };
  });
  // Moves are shares of each leg's own entry price, so they hold across contract multipliers.
  const pair = (danger: CalculatorLeg, other: CalculatorLeg): ProtectionPair => {
    const move = liquidationMove(danger.role) * stopShare;
    const direction = Math.sign(move);
    return {
      stop: { exchange: danger.exchange, role: danger.role, price: danger.entryPrice * (1 + move) },
      takeProfit: { exchange: other.exchange, role: other.role, price: other.entryPrice * (1 + move + direction * takeProfitGap) },
      move,
    };
  };
  const marginPerLegUsd = entry.legs.map((leg) => leg.notionalUsd / leverage);
  return {
    leverage,
    marginPerLegUsd,
    totalMarginUsd: marginPerLegUsd[0] + marginPerLegUsd[1],
    liquidation,
    up: pair(short, long),
    down: pair(long, short),
  };
}

/** Five significant digits, the way exchanges show small prices: 0,048553 · 47 863. */
export function formatLevel(price: number): string {
  return new Intl.NumberFormat("ru-RU", { maximumSignificantDigits: 5 }).format(price);
}

/** A row of a pair with its best prices; the spread fields are there on arbitrage rows. */
export type QuotedPairRow = {
  exchangeA: string; exchangeB: string; multiplierA: number; multiplierB: number;
  bidPriceA: number; askPriceA: number; bidPriceB: number; askPriceB: number;
  shortExchange?: string; priceSpread?: number; priceSpreadPercent?: number;
};

/**
 * The row with the best prices of the loaded books in place of the quotes snapshot's, so a page that
 * prices fills on the books shows the same prices everywhere: the snapshot is up to 10 s old, a book
 * up to a few seconds. A leg without a book keeps its snapshot prices. The price spread is recomputed
 * as the backend does it: short bid over long ask per coin, % of their middle.
 */
export function withBookPrices<T extends QuotedPairRow>(row: T, books: Partial<Record<string, OrderBook>>): T {
  const best = (exchange: string) => {
    const book = books[exchange];
    return book?.bids[0] && book.asks[0] ? { bid: book.bids[0].price, ask: book.asks[0].price } : null;
  };
  const a = best(row.exchangeA);
  const b = best(row.exchangeB);
  if (!a && !b) return row;
  const next: T = {
    ...row,
    ...(a && { bidPriceA: a.bid, askPriceA: a.ask }),
    ...(b && { bidPriceB: b.bid, askPriceB: b.ask }),
  };
  if (row.shortExchange != null && row.priceSpread != null) {
    const shortIsA = row.shortExchange === row.exchangeA;
    const shortBid = (shortIsA ? next.bidPriceA : next.bidPriceB) / (shortIsA ? row.multiplierA : row.multiplierB);
    const longAsk = (shortIsA ? next.askPriceB : next.askPriceA) / (shortIsA ? row.multiplierB : row.multiplierA);
    next.priceSpread = shortBid - longAsk;
    next.priceSpreadPercent = 100 * (shortBid - longAsk) / ((shortBid + longAsk) / 2);
  }
  return next;
}

/** Price move with a sign, in whole percent: 0.33 → "+33%". */
export const signedShare = (move: number) => `${move > 0 ? "+" : "−"}${formatNumber(Math.abs(move) * 100, { maximumFractionDigits: 0 })}%`;

/** Payback as a bare duration; "—" when it never pays back. */
export function paybackText(payback: Payback | null) {
  return payback?.hours == null ? "—" : formatPayback(payback.hours);
}

/** The calculated position for the positions page: size per leg and the entry price from the book. */
export function positionDraft(row: FundingArbitrageDto, legs: readonly CalculatorLeg[]): PositionDraft {
  const [short, long] = [legs.find((item) => item.role === "Short"), legs.find((item) => item.role === "Long")];
  // Six significant digits: the user corrects them to the fills anyway, and 3449,52482795 reads as noise.
  const round = (value: number | undefined) => value === undefined ? undefined : Number(value.toPrecision(6));
  return {
    symbol: row.symbol,
    shortExchange: row.shortExchange,
    longExchange: row.longExchange,
    shortQuantity: round(short?.quantity),
    longQuantity: round(long?.quantity),
    shortEntryPrice: round(short ? short.entryFill?.averagePrice ?? short.entryPrice : undefined),
    longEntryPrice: round(long ? long.entryFill?.averagePrice ?? long.entryPrice : undefined),
  };
}
