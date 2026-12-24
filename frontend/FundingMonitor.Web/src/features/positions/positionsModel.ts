import type { FundingArbitrageDto } from "../../types";
import type { Fill } from "../terminal/terminalModel";
import type { components } from "../../types/generated/api";

export type PositionDto = components["schemas"]["PositionDto"];
export type SavePositionRequest = components["schemas"]["SavePositionRequest"];

/** The row of the pair with the position's sides, from `GET /Arbitrage/funding/pair`. */
export type PositionRow = Pick<FundingArbitrageDto,
  | "exchangeA" | "exchangeB" | "symbolA" | "symbolB" | "multiplierA" | "multiplierB"
  | "bidPriceA" | "askPriceA" | "bidPriceB" | "askPriceB" | "markPriceA" | "markPriceB"
  | "fundingRateA" | "fundingRateB" | "fundingIntervalHoursA" | "fundingIntervalHoursB"
  | "nextFundingTimeA" | "nextFundingTimeB" | "exchangeAUrl" | "exchangeBUrl" | "aprSpread" | "assetType">;

export type PositionRole = "Short" | "Long";

/** One leg of an open position, valued at the current quotes when the pair is quoted. */
export type PositionLeg = {
  role: PositionRole;
  exchange: string;
  symbol: string;
  url?: string;
  /** Coins per unit of the exchange symbol (1000 for 1000PEPE); null without quotes. */
  multiplier: number | null;
  /** Size and average entry price in units of the exchange symbol, as entered. */
  quantity: number;
  entryPrice: number;
  /** Mark price of the leg, as on the exchange; the middle of the book when the exchange gave none. */
  markPrice: number | null;
  /** Price the leg closes at now: the short buys back at the ask, the long sells at the bid. */
  exitPrice: number | null;
  /** Value of the leg at the mark price. */
  notionalUsd: number | null;
  /** Unrealized P&L at the mark price, as the exchange shows it. */
  pnlUsd: number | null;
  /** P&L if the leg were closed now at the best price of the book. */
  exitPnlUsd: number | null;
  /** Rate per payment; the short receives a positive rate, the long pays it. */
  fundingRate: number | null;
  intervalHours: number | null;
  nextFundingTime: number | null;
  /** Next payment to the leg at the current rate on its value; negative when the leg pays. */
  nextPaymentUsd: number | null;
};

export type PositionState = {
  legs: [PositionLeg, PositionLeg];
  /** False when the pair has no quotes now: prices and P&L are unknown. */
  quoted: boolean;
  pnlUsd: number | null;
  exitPnlUsd: number | null;
  /** Price spread per coin at entry: short entry over long entry, % of their middle. */
  entrySpreadPercent: number | null;
  /** Spread the position would close at now: short ask over long bid, % of their middle. */
  exitSpreadPercent: number | null;
  /** Short coins minus long coins, as a share of the larger leg; 0 is an even hedge. */
  hedgeImbalance: number | null;
  /** APR of the short minus the long by current rates: negative when the position pays. */
  aprSpread: number | null;
  /** Funding of both legs per day at the current rates on their values. */
  dailyUsd: number | null;
};

/** A hedge whose legs differ by more than this share of the larger one is shown as uneven. */
export const HEDGE_TOLERANCE = 0.02;

const spreadPercent = (high: number, low: number) => 100 * (high - low) / ((high + low) / 2);

function quoteOf(row: PositionRow, exchange: string) {
  const isA = row.exchangeA === exchange;
  if (!isA && row.exchangeB !== exchange) return null;
  const bid = isA ? row.bidPriceA : row.bidPriceB;
  const ask = isA ? row.askPriceA : row.askPriceB;
  const nextFundingTime = Date.parse(isA ? row.nextFundingTimeA : row.nextFundingTimeB);
  return {
    url: isA ? row.exchangeAUrl : row.exchangeBUrl,
    multiplier: isA ? row.multiplierA : row.multiplierB,
    bid,
    ask,
    mark: (isA ? row.markPriceA : row.markPriceB) ?? (bid + ask) / 2,
    rate: isA ? row.fundingRateA : row.fundingRateB,
    intervalHours: isA ? row.fundingIntervalHoursA : row.fundingIntervalHoursB,
    nextFundingTime: Number.isFinite(nextFundingTime) ? nextFundingTime : null,
  };
}

function leg(role: PositionRole, position: PositionDto, row: PositionRow | undefined): PositionLeg {
  const short = role === "Short";
  const exchange = short ? position.shortExchange : position.longExchange;
  const quantity = short ? position.shortQuantity : position.longQuantity;
  const entryPrice = short ? position.shortEntryPrice : position.longEntryPrice;
  const quote = row ? quoteOf(row, exchange) : null;
  const side = short ? -1 : 1;
  const notionalUsd = quote ? quantity * quote.mark : null;
  const exitPrice = quote ? (short ? quote.ask : quote.bid) : null;
  return {
    role,
    exchange,
    symbol: short ? position.shortSymbol : position.longSymbol,
    url: quote?.url,
    multiplier: quote?.multiplier ?? null,
    quantity,
    entryPrice,
    markPrice: quote?.mark ?? null,
    exitPrice,
    notionalUsd,
    pnlUsd: quote ? side * (quote.mark - entryPrice) * quantity : null,
    exitPnlUsd: exitPrice != null ? side * (exitPrice - entryPrice) * quantity : null,
    fundingRate: quote?.rate ?? null,
    intervalHours: quote?.intervalHours ?? null,
    nextFundingTime: quote?.nextFundingTime ?? null,
    nextPaymentUsd: quote && notionalUsd != null ? -side * quote.rate * notionalUsd : null,
  };
}

const sum = (values: readonly (number | null)[]) =>
  values.every((value) => value != null) ? (values as number[]).reduce((total, value) => total + value, 0) : null;

/** The position valued at the pair's current quotes; without a row only what was entered is known. */
export function positionState(position: PositionDto, row: PositionRow | undefined): PositionState {
  const legs: [PositionLeg, PositionLeg] = [leg("Short", position, row), leg("Long", position, row)];
  const [short, long] = legs;
  const quoted = short.markPrice != null && long.markPrice != null;
  const perCoin = (item: PositionLeg, price: number | null) =>
    item.multiplier && price != null ? price / item.multiplier : null;

  const shortEntry = perCoin(short, short.entryPrice);
  const longEntry = perCoin(long, long.entryPrice);
  const shortExit = perCoin(short, short.exitPrice);
  const longExit = perCoin(long, long.exitPrice);
  const shortCoins = short.multiplier ? short.quantity * short.multiplier : null;
  const longCoins = long.multiplier ? long.quantity * long.multiplier : null;
  const daily = legs.map((item) => item.nextPaymentUsd != null && item.intervalHours
    ? item.nextPaymentUsd * 24 / item.intervalHours : null);

  return {
    legs,
    quoted,
    pnlUsd: quoted ? sum([short.pnlUsd, long.pnlUsd]) : null,
    exitPnlUsd: quoted ? sum([short.exitPnlUsd, long.exitPnlUsd]) : null,
    entrySpreadPercent: shortEntry != null && longEntry != null ? spreadPercent(shortEntry, longEntry) : null,
    exitSpreadPercent: shortExit != null && longExit != null ? spreadPercent(shortExit, longExit) : null,
    hedgeImbalance: shortCoins != null && longCoins != null
      ? (shortCoins - longCoins) / Math.max(shortCoins, longCoins) : null,
    aprSpread: quoted && row ? row.aprSpread : null,
    dailyUsd: quoted ? sum(daily) : null,
  };
}

/** One leg closed now: bought back (short) or sold (long) through the book for its whole size. */
export type ExitLeg = {
  role: PositionRole;
  exchange: string;
  /** Average price of closing the whole leg; the best price when the book is not loaded. */
  price: number;
  /** True when the price walks the book, false when it is only the best price. */
  byBook: boolean;
  /** Price worse than the best one, share of it and USDT; 0 without the book. */
  slippage: number;
  slippageUsd: number;
  /** False when the book read does not cover the leg: the price is for the part it covers. */
  enough: boolean;
  /** Value of the book side read, for the shortfall warning. */
  availableUsd: number | null;
  pnlUsd: number;
  feeUsd: number;
};

export type ExitPlan = {
  legs: [ExitLeg, ExitLeg];
  /** Price spread per coin the legs close at: short buy-back over long sale, % of their middle. */
  spreadPercent: number | null;
  /** P&L of both legs at the closing prices, before fees. */
  pnlUsd: number;
  feesUsd: number;
  slippageUsd: number;
  /** What closing now adds to the account: P&L minus exit fees. Without funding and entry fees. */
  netUsd: number;
  /** A book does not cover its leg: the result is better than it will be. */
  shortfall: boolean;
};

/**
 * Closing the position now: each leg through its side of the book (the short buys at the asks, the long
 * sells into the bids) for its whole size, with the taker fee of its exchange, % per leg. A leg without
 * a book closes at the best price. Null without quotes.
 */
export function exitPlan(state: PositionState, fills: Partial<Record<string, Fill | null>>, feePercent: Partial<Record<string, number>>): ExitPlan | null {
  if (!state.quoted) return null;
  const build = (item: PositionLeg): ExitLeg | null => {
    const fill = fills[item.exchange] ?? null;
    const price = fill?.averagePrice ?? item.exitPrice;
    if (price == null) return null;
    const side = item.role === "Short" ? -1 : 1;
    return {
      role: item.role,
      exchange: item.exchange,
      price,
      byBook: fill != null,
      slippage: fill?.slippage ?? 0,
      slippageUsd: fill?.slippageUsd ?? 0,
      enough: fill?.enough ?? true,
      availableUsd: fill?.availableUsd ?? null,
      pnlUsd: side * (price - item.entryPrice) * item.quantity,
      feeUsd: item.quantity * price * (feePercent[item.exchange] ?? 0) / 100,
    };
  };
  const short = build(state.legs[0]);
  const long = build(state.legs[1]);
  if (!short || !long) return null;
  const [shortMultiplier, longMultiplier] = [state.legs[0].multiplier, state.legs[1].multiplier];
  const pnlUsd = short.pnlUsd + long.pnlUsd;
  const feesUsd = short.feeUsd + long.feeUsd;
  return {
    legs: [short, long],
    spreadPercent: shortMultiplier && longMultiplier
      ? spreadPercent(short.price / shortMultiplier, long.price / longMultiplier) : null,
    pnlUsd,
    feesUsd,
    slippageUsd: short.slippageUsd + long.slippageUsd,
    netUsd: pnlUsd - feesUsd,
    shortfall: !short.enough || !long.enough,
  };
}

/** Path of the page of one position. */
export function positionPath(id: string): string {
  return `/positions/${encodeURIComponent(id)}`;
}

/** A typed amount: spaces and a decimal comma allowed. Undefined unless a positive number. */
export function parsePositive(text: string): number | undefined {
  const value = Number(text.replace(/[\s\u00a0]/g, "").replace(",", "."));
  return text.trim() !== "" && Number.isFinite(value) && value > 0 ? value : undefined;
}

/** A number as typed in a field: no grouping, a decimal comma, as many digits as it has. */
export function toInputText(value: number | null | undefined): string {
  if (value == null || !Number.isFinite(value)) return "";
  return String(Number(value.toPrecision(12))).replace(".", ",");
}

const pad = (value: number) => String(value).padStart(2, "0");

/** Local time for a `datetime-local` field, to the minute. */
export function toLocalInput(time: number): string {
  const date = new Date(time);
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}T${pad(date.getHours())}:${pad(date.getMinutes())}`;
}

/** The value of a `datetime-local` field as an ISO time; undefined when empty or invalid. */
export function fromLocalInput(value: string): string | undefined {
  const time = new Date(value).getTime();
  return value && Number.isFinite(time) ? new Date(time).toISOString() : undefined;
}

/** What the add and edit form holds: text as typed. */
export type PositionForm = {
  symbol: string;
  shortExchange: string;
  longExchange: string;
  shortQuantity: string;
  longQuantity: string;
  shortEntryPrice: string;
  longEntryPrice: string;
  openedAt: string;
  note: string;
};

/** A new position suggested from the entry terminal, carried in the navigation state. */
export type PositionDraft = Partial<Pick<PositionDto,
  "symbol" | "shortExchange" | "longExchange" | "shortQuantity" | "longQuantity" | "shortEntryPrice" | "longEntryPrice">>;

/** Navigation state is user-controlled history state: keep only well-formed fields. */
export function readPositionDraft(value: unknown): PositionDraft | null {
  if (!value || typeof value !== "object") return null;
  const state = (value as Record<string, unknown>).positionDraft;
  if (!state || typeof state !== "object") return null;
  const item = state as Record<string, unknown>;
  const text = (key: string) => typeof item[key] === "string" && item[key] ? item[key] as string : undefined;
  const amount = (key: string) => typeof item[key] === "number" && Number.isFinite(item[key]) && (item[key] as number) > 0
    ? item[key] as number : undefined;
  return {
    symbol: text("symbol"),
    shortExchange: text("shortExchange"),
    longExchange: text("longExchange"),
    shortQuantity: amount("shortQuantity"),
    longQuantity: amount("longQuantity"),
    shortEntryPrice: amount("shortEntryPrice"),
    longEntryPrice: amount("longEntryPrice"),
  };
}

export function formFromPosition(position: PositionDto | PositionDraft | null, now: number): PositionForm {
  const opened = position && "openedAtUtc" in position ? Date.parse(position.openedAtUtc) : now;
  return {
    symbol: position?.symbol?.replace(/-USDT$/, "") ?? "",
    shortExchange: position?.shortExchange ?? "",
    longExchange: position?.longExchange ?? "",
    shortQuantity: toInputText(position?.shortQuantity),
    longQuantity: toInputText(position?.longQuantity),
    shortEntryPrice: toInputText(position?.shortEntryPrice),
    longEntryPrice: toInputText(position?.longEntryPrice),
    openedAt: toLocalInput(Number.isFinite(opened) ? opened : now),
    note: position && "note" in position ? position.note ?? "" : "",
  };
}

/** FIGHT and fight-usdt both mean FIGHT-USDT. */
export function formSymbol(text: string): string {
  const upper = text.trim().toUpperCase();
  return !upper || upper.includes("-") ? upper : `${upper}-USDT`;
}

export type FormField = keyof PositionForm;

/**
 * The request for the form, or the fields to fix. The exchange symbols come from the pair's row:
 * the user names the coin, the exchanges may list it as 1000PEPE.
 */
export function buildSaveRequest(form: PositionForm, legs: { shortSymbol?: string; longSymbol?: string }):
  { request: SavePositionRequest; invalid?: undefined } | { request?: undefined; invalid: FormField[] } {
  const invalid: FormField[] = [];
  const symbol = formSymbol(form.symbol);
  if (!symbol) invalid.push("symbol");
  if (!form.shortExchange) invalid.push("shortExchange");
  if (!form.longExchange || form.longExchange === form.shortExchange) invalid.push("longExchange");
  const amounts = {
    shortQuantity: parsePositive(form.shortQuantity),
    longQuantity: parsePositive(form.longQuantity),
    shortEntryPrice: parsePositive(form.shortEntryPrice),
    longEntryPrice: parsePositive(form.longEntryPrice),
  };
  for (const [field, value] of Object.entries(amounts)) if (value === undefined) invalid.push(field as FormField);
  const openedAtUtc = fromLocalInput(form.openedAt);
  if (!openedAtUtc) invalid.push("openedAt");
  if (invalid.length || !legs.shortSymbol || !legs.longSymbol) return { invalid };
  return {
    request: {
      symbol,
      shortExchange: form.shortExchange,
      longExchange: form.longExchange,
      shortSymbol: legs.shortSymbol,
      longSymbol: legs.longSymbol,
      shortQuantity: amounts.shortQuantity!,
      longQuantity: amounts.longQuantity!,
      shortEntryPrice: amounts.shortEntryPrice!,
      longEntryPrice: amounts.longEntryPrice!,
      openedAtUtc,
      note: form.note.trim() || null,
    },
  };
}

/** Exchange symbols of the legs from the pair's row. */
export function legSymbols(row: Pick<FundingArbitrageDto, "exchangeA" | "symbolA" | "symbolB" | "shortExchange"> | undefined) {
  if (!row) return {};
  const shortIsA = row.shortExchange === row.exchangeA;
  return { shortSymbol: shortIsA ? row.symbolA : row.symbolB, longSymbol: shortIsA ? row.symbolB : row.symbolA };
}
