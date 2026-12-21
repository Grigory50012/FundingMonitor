import assert from "node:assert/strict";
import test from "node:test";
import { readFile } from "node:fs/promises";
import ts from "typescript";

const source = await readFile(new URL("../src/features/positions/positionsModel.ts", import.meta.url), "utf8");
const { outputText } = ts.transpileModule(source, { compilerOptions: { module: ts.ModuleKind.ESNext, target: ts.ScriptTarget.ES2022 } });
const model = await import(`data:text/javascript;base64,${Buffer.from(outputText).toString("base64")}`);

const close = (actual, expected, digits = 9) => assert.ok(Math.abs(actual - expected) < 10 ** -digits, `${actual} ≠ ${expected}`);

// A million PEPE: Binance lists it as 1000PEPE (1000 units), Bybit as PEPE.
const position = {
  id: "p1", symbol: "PEPE-USDT",
  shortExchange: "Binance", shortSymbol: "1000PEPE-USDT", longExchange: "Bybit", longSymbol: "PEPE-USDT",
  shortQuantity: 1000, longQuantity: 1_000_000, shortEntryPrice: 0.0112, longEntryPrice: 0.0000111,
  openedAtUtc: "2026-12-18T06:30:00Z", closedAtUtc: null, note: null,
};
const row = {
  exchangeA: "Binance", exchangeB: "Bybit", symbolA: "1000PEPE-USDT", symbolB: "PEPE-USDT",
  multiplierA: 1000, multiplierB: 1,
  bidPriceA: 0.011, askPriceA: 0.01101, bidPriceB: 0.000011, askPriceB: 0.00001101,
  markPriceA: 0.011005, markPriceB: 0.000011,
  fundingRateA: 0.0001, fundingRateB: 0.00005, fundingIntervalHoursA: 8, fundingIntervalHoursB: 4,
  nextFundingTimeA: "2026-12-19T00:00:00Z", nextFundingTimeB: "2026-12-18T20:00:00Z",
  exchangeAUrl: "https://binance", exchangeBUrl: "https://bybit", aprSpread: 0.0137,
  shortExchange: "Binance",
};

test("P&L is valued at the mark price, as the exchanges show it, and at the book for closing", () => {
  const state = model.positionState(position, row);
  const [short, long] = state.legs;
  close(short.pnlUsd, (0.0112 - 0.011005) * 1000);
  close(long.pnlUsd, (0.000011 - 0.0000111) * 1_000_000);
  close(state.pnlUsd, 0.195 - 0.1);
  // The short buys back at the ask, the long sells at the bid.
  close(short.exitPnlUsd, (0.0112 - 0.01101) * 1000);
  close(state.exitPnlUsd, 0.19 - 0.1);
  assert.equal(state.quoted, true);
});

test("spreads compare one coin across exchanges that list it in different units", () => {
  const state = model.positionState(position, row);
  close(state.entrySpreadPercent, 100 * (0.0000112 - 0.0000111) / 0.00001115);
  close(state.exitSpreadPercent, 100 * (0.00001101 - 0.000011) / 0.000011005);
  assert.equal(state.hedgeImbalance, 0);
});

test("the short receives a positive rate and the long pays it, per payment and per day", () => {
  const state = model.positionState(position, row);
  const [short, long] = state.legs;
  close(short.nextPaymentUsd, 0.0001 * 1000 * 0.011005);
  close(long.nextPaymentUsd, -0.00005 * 1_000_000 * 0.000011);
  close(state.dailyUsd, 0.0001 * 11.005 * 3 - 0.00005 * 11 * 6);
  assert.equal(short.nextFundingTime, Date.parse("2026-12-19T00:00:00Z"));
});

test("an uneven hedge is measured in coins, not in exchange units", () => {
  const state = model.positionState({ ...position, longQuantity: 950_000 }, row);
  close(state.hedgeImbalance, 0.05);
  assert.ok(Math.abs(state.hedgeImbalance) > model.HEDGE_TOLERANCE);
});

test("without quotes only what was entered is known", () => {
  const state = model.positionState(position, undefined);
  assert.equal(state.quoted, false);
  assert.equal(state.pnlUsd, null);
  assert.equal(state.entrySpreadPercent, null);
  assert.equal(state.legs[0].entryPrice, 0.0112);
});

test("without a mark price the leg is valued at the middle of the book", () => {
  const state = model.positionState(position, { ...row, markPriceA: null });
  close(state.legs[0].markPrice, (0.011 + 0.01101) / 2);
});

test("the form becomes a request with the exchange symbols of the pair", () => {
  const form = {
    symbol: "pepe", shortExchange: "Binance", longExchange: "Bybit",
    shortQuantity: "1 000", longQuantity: "1000000", shortEntryPrice: "0,0112", longEntryPrice: "0.0000111",
    openedAt: "2026-12-18T09:30", note: "  ",
  };
  const { request } = model.buildSaveRequest(form, model.legSymbols(row));
  assert.equal(request.symbol, "PEPE-USDT");
  assert.equal(request.shortSymbol, "1000PEPE-USDT");
  assert.equal(request.longSymbol, "PEPE-USDT");
  assert.equal(request.shortQuantity, 1000);
  assert.equal(request.shortEntryPrice, 0.0112);
  assert.equal(request.note, null);
  assert.equal(request.openedAtUtc, new Date("2026-12-18T09:30").toISOString());
});

test("an invalid form names the fields to fix and sends nothing", () => {
  const form = model.formFromPosition(null, Date.parse("2026-12-18T09:30:00Z"));
  const result = model.buildSaveRequest({ ...form, symbol: "BTC", shortExchange: "Bybit", longExchange: "Bybit", shortQuantity: "0" }, {});
  assert.equal(result.request, undefined);
  assert.deepEqual(result.invalid.sort(), ["longEntryPrice", "longExchange", "longQuantity", "shortEntryPrice", "shortQuantity"]);
  // Valid fields but no pair row: the exchange symbols are unknown, so nothing is sent either.
  const noRow = model.buildSaveRequest({ ...model.formFromPosition(position, 0) }, {});
  assert.deepEqual(noRow.invalid, []);
});

test("a stored position fills the form as typed numbers", () => {
  const form = model.formFromPosition(position, 0);
  assert.equal(form.symbol, "PEPE");
  assert.equal(form.longEntryPrice, "0,0000111");
  assert.equal(form.shortQuantity, "1000");
  assert.equal(form.openedAt, model.toLocalInput(Date.parse("2026-12-18T06:30:00Z")));
});

test("a draft from history state keeps only well-formed fields", () => {
  assert.equal(model.readPositionDraft(null), null);
  assert.equal(model.readPositionDraft({}), null);
  const draft = model.readPositionDraft({ positionDraft: { symbol: "PEPE-USDT", shortQuantity: -1, longQuantity: 5, shortExchange: 3 } });
  assert.deepEqual(draft, {
    symbol: "PEPE-USDT", shortExchange: undefined, longExchange: undefined,
    shortQuantity: undefined, longQuantity: 5, shortEntryPrice: undefined, longEntryPrice: undefined,
  });
});

test("closing walks each leg's book for its whole size and takes the exit fees off", () => {
  const state = model.positionState(position, row);
  const fills = {
    // The short buys back 1000 units through the asks: half at the best ask, half one tick higher.
    Binance: { averagePrice: 0.011015, bestPrice: 0.01101, slippage: 0.000005 / 0.01101, slippageUsd: 0.005, enough: true, availableUsd: 100, levelsUsed: 2 },
  };
  const plan = model.exitPlan(state, fills, { Binance: 0.05, Bybit: 0.055 });
  const [short, long] = plan.legs;
  assert.equal(short.byBook, true);
  close(short.pnlUsd, (0.0112 - 0.011015) * 1000);
  // Bybit has no book: the long sells at the best bid.
  assert.equal(long.byBook, false);
  close(long.price, 0.000011);
  close(long.pnlUsd, (0.000011 - 0.0000111) * 1_000_000);
  close(short.feeUsd, 1000 * 0.011015 * 0.0005);
  close(long.feeUsd, 1_000_000 * 0.000011 * 0.00055);
  close(plan.netUsd, plan.pnlUsd - short.feeUsd - long.feeUsd);
  close(plan.slippageUsd, 0.005);
  // Per coin: 0.011015 / 1000 over 0.000011.
  close(plan.spreadPercent, 100 * (0.000011015 - 0.000011) / 0.0000110075);
  assert.equal(plan.shortfall, false);
});

test("closing reports a book that does not cover a leg and needs quotes", () => {
  const state = model.positionState(position, row);
  const thin = { averagePrice: 0.01102, bestPrice: 0.01101, slippage: 0.001, slippageUsd: 0.01, enough: false, availableUsd: 5, levelsUsed: 3 };
  assert.equal(model.exitPlan(state, { Binance: thin }, {}).shortfall, true);
  assert.equal(model.exitPlan(model.positionState(position, undefined), {}, {}), null);
});
