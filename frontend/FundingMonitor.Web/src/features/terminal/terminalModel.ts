/**
 * Entry calculator of the terminal: what a pair costs to enter and exit and how fast funding pays it back.
 * Pure functions without runtime imports (tested with node --test).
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
  /** Taker fee per exchange, percent (0.05 = 0.05%). */
  takerFeePercent: Partial<Record<string, number>>;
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
};

export type Payback = {
  /** Funding per day, USDT. */
  dailyUsd: number;
  /** Hours until funding covers the costs; null when it never does. */
  hours: number | null;
};

export type CalculatorResult = {
  coins: number;
  legs: [CalculatorLeg, CalculatorLeg];
  /** Gain from the price spread at entry: short bid above long ask is a gain. */
  entrySpreadUsd: number;
  entryFeesUsd: number;
  /** Exit at the same prices and fees. */
  exitFeesUsd: number;
  /** Fees in and out minus the entry spread; assumes the price spread closes by the exit. */
  costUsd: number;
  /** Funding of the nearest payment time (both legs, if they pay together). */
  nextPayment: { timeMs: number; usd: number } | null;
  /** By current rates, and by the spread APR of past payments over 3 and 7 days. */
  payback: { current: Payback; days3: Payback | null; days7: Payback | null };
};

const DEFAULT_FEE_PERCENT = 0.05;

function leg(row: CalculatorRow, side: "A" | "B") {
  return side === "A"
    ? { exchange: row.exchangeA, symbol: row.symbolA, multiplier: row.multiplierA, bid: row.bidPriceA, ask: row.askPriceA, rate: row.fundingRateA, next: row.nextFundingTimeA }
    : { exchange: row.exchangeB, symbol: row.symbolB, multiplier: row.multiplierB, bid: row.bidPriceB, ask: row.askPriceB, rate: row.fundingRateB, next: row.nextFundingTimeB };
}

function payback(dailyPercent: number, sizeUsd: number, costUsd: number): Payback {
  const dailyUsd = sizeUsd * dailyPercent / 100;
  if (costUsd <= 0) return { dailyUsd, hours: 0 };
  return { dailyUsd, hours: dailyUsd > 0 ? costUsd / dailyUsd * 24 : null };
}

/**
 * Both legs hold the same number of coins, so the hedge is exact; the size sets the coins at the
 * average entry price per coin. Null when the size or the prices are not usable.
 */
export function calculateEntry(row: CalculatorRow, input: CalculatorInput): CalculatorResult | null {
  const shortSide = row.shortExchange === row.exchangeB ? "B" : "A";
  const short = leg(row, shortSide);
  const long = leg(row, shortSide === "A" ? "B" : "A");
  const shortCoinPrice = short.bid / short.multiplier;
  const longCoinPrice = long.ask / long.multiplier;
  if (!(input.sizeUsd > 0) || !(shortCoinPrice > 0) || !(longCoinPrice > 0)) return null;

  const coins = input.sizeUsd / ((shortCoinPrice + longCoinPrice) / 2);
  const build = (role: "Short" | "Long", source: ReturnType<typeof leg>): CalculatorLeg => {
    const entryPrice = role === "Short" ? source.bid : source.ask;
    const quantity = coins / source.multiplier;
    const notionalUsd = quantity * entryPrice;
    const feePercent = input.takerFeePercent[source.exchange] ?? DEFAULT_FEE_PERCENT;
    const next = Date.parse(source.next);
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
      // A positive rate is paid by longs to shorts.
      nextPaymentUsd: (role === "Short" ? 1 : -1) * source.rate * notionalUsd,
      nextFundingTime: Number.isFinite(next) ? next : null,
    };
  };
  const legs: [CalculatorLeg, CalculatorLeg] = [build("Short", short), build("Long", long)];

  const entrySpreadUsd = coins * (shortCoinPrice - longCoinPrice);
  const entryFeesUsd = legs[0].entryFeeUsd + legs[1].entryFeeUsd;
  const exitFeesUsd = entryFeesUsd;
  const costUsd = entryFeesUsd + exitFeesUsd - entrySpreadUsd;

  const times = legs.map((item) => item.nextFundingTime).filter((time): time is number => time != null);
  const nextTime = times.length > 0 ? Math.min(...times) : null;
  const nextPayment = nextTime == null ? null : {
    timeMs: nextTime,
    // Payment times differ by milliseconds between exchanges: the same second is the same payment.
    usd: legs
      .filter((item) => item.nextFundingTime != null && Math.abs(item.nextFundingTime - nextTime) < 1000)
      .reduce((sum, item) => sum + item.nextPaymentUsd, 0),
  };

  const history = (apr: number | null | undefined) => apr == null ? null : payback(apr / 365, input.sizeUsd, costUsd);
  return {
    coins,
    legs,
    entrySpreadUsd,
    entryFeesUsd,
    exitFeesUsd,
    costUsd,
    nextPayment,
    payback: {
      current: payback(row.aprSpread / 365, input.sizeUsd, costUsd),
      days3: history(row.spreadApr3d),
      days7: history(row.spreadApr7d),
    },
  };
}

/** Parses a user-typed amount: "1000", "1 000", "1000,5"; undefined when it is not a positive number. */
export function parseAmount(value: string): number | undefined {
  const normalized = value.replace(/\s/g, "").replace(",", ".");
  if (!/^(\d+(\.\d*)?|\.\d+)$/.test(normalized)) return undefined;
  const parsed = Number(normalized);
  return Number.isFinite(parsed) && parsed > 0 ? parsed : undefined;
}

/** «11 ч», «2,5 д»; null — «не окупается». */
export function formatPayback(hours: number | null): string {
  if (hours == null) return "не окупается";
  if (hours < 1) return "< 1 ч";
  if (hours < 48) return `${Math.round(hours)} ч`;
  const days = hours / 24;
  return `${days < 10 ? days.toFixed(1).replace(".", ",") : Math.round(days)} д`;
}
