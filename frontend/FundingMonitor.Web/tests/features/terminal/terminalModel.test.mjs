import assert from "node:assert/strict";
import test from "node:test";
import * as model from "../../../src/features/terminal/terminalModel.ts";

// FIGHT on 2026-12-11: Short Binance, Long Bybit, both pay at 16:00 UTC (Binance a few ms late).
const fight = {
  exchangeA: "Binance", exchangeB: "Bybit", symbolA: "FIGHT-USDT", symbolB: "FIGHT-USDT",
  multiplierA: 1, multiplierB: 1,
  bidPriceA: 0.035, askPriceA: 0.03501, bidPriceB: 0.03499, askPriceB: 0.035,
  fundingRateA: 0.000264, fundingRateB: 0.00005,
  fundingIntervalHoursA: 4, fundingIntervalHoursB: 4,
  nextFundingTimeA: "2026-12-11T16:00:00.003Z", nextFundingTimeB: "2026-12-11T16:00:00Z",
  shortExchange: "Binance", aprSpread: 46.9, spreadApr3d: 106.6, spreadApr7d: null,
};
const close = (actual, expected, digits = 6) => assert.ok(Math.abs(actual - expected) < 10 ** -digits, `${actual} ≠ ${expected}`);

test("both legs get the same coins and the short enters at bid, the long at ask", () => {
  const result = model.calculateEntry(fight, { sizeUsd: 1400, takerFeePercent: { Binance: 0.05, Bybit: 0.11 } });
  close(result.coins, 40_000);
  const [short, long] = result.legs;
  assert.equal(short.role, "Short"); assert.equal(short.exchange, "Binance"); assert.equal(short.entryPrice, 0.035);
  assert.equal(long.role, "Long"); assert.equal(long.exchange, "Bybit"); assert.equal(long.entryPrice, 0.035);
  close(short.quantity, 40_000); close(long.quantity, 40_000);
  close(short.entryFeeUsd, 0.7); close(long.entryFeeUsd, 1.54);
});

test("costs are fees in and out minus the entry spread", () => {
  const result = model.calculateEntry({ ...fight, bidPriceA: 0.0351 }, { sizeUsd: 1400, takerFeePercent: { Binance: 0.05, Bybit: 0.11 } });
  // 0.0001 per coin in favour of the entry
  close(result.entrySpreadUsd, result.coins * 0.0001);
  close(result.costUsd, result.entryFeesUsd * 2 - result.entrySpreadUsd);
});

test("each leg pays on its own notional and schedule", () => {
  // EWY on 2026-12-15: Binance moved to hourly payments, Bybit pays every 8 h.
  const ewy = {
    ...fight, symbolA: "EWY-USDT", symbolB: "EWY-USDT",
    bidPriceA: 140.6, askPriceA: 140.61, bidPriceB: 131.59, askPriceB: 131.6,
    fundingRateA: -0.000228, fundingRateB: -0.025, fundingIntervalHoursA: 1, fundingIntervalHoursB: 8,
    nextFundingTimeA: "2026-12-14T23:00:00Z", nextFundingTimeB: "2026-12-15T00:00:00Z", aprSpread: 2537.8,
  };
  const result = model.calculateEntry(ewy, { sizeUsd: 4100, takerFeePercent: {} });
  const [short, long] = result.legs;
  close(short.notionalUsd, result.coins * 140.6); close(long.notionalUsd, result.coins * 131.6);
  close(short.nextPaymentUsd, -0.000228 * short.notionalUsd);
  close(long.nextPaymentUsd, 0.025 * long.notionalUsd);
  close(short.dailyUsd, short.nextPaymentUsd * 24); close(long.dailyUsd, long.nextPaymentUsd * 3);
  // The payments add up to the day; the pair APR on 4100 $ would overstate it, as the long is smaller.
  close(result.payback.current.dailyUsd, short.dailyUsd + long.dailyUsd);
  assert.ok(result.payback.current.dailyUsd < 4100 * 2537.8 / 365 / 100);
});

test("without an interval the day falls back to the pair APR on the leg size", () => {
  const result = model.calculateEntry({ ...fight, fundingIntervalHoursB: null }, { sizeUsd: 1400, takerFeePercent: {} });
  assert.equal(result.legs[1].dailyUsd, null);
  close(result.payback.current.dailyUsd, 1400 * 46.9 / 365 / 100);
});

test("payback by current rates and by the 3-day spread; missing history gives null", () => {
  const result = model.calculateEntry(fight, { sizeUsd: 1400, takerFeePercent: { Binance: 0.05, Bybit: 0.11 } });
  close(result.payback.current.dailyUsd, 1400 * (0.000264 - 0.00005) * 6);
  close(result.payback.days3.dailyUsd, 1400 * 106.6 / 365 / 100);
  close(result.payback.current.hours, result.costUsd / result.payback.current.dailyUsd * 24);
  assert.ok(result.payback.days3.hours < result.payback.current.hours);
  assert.equal(result.payback.days7, null);
});

test("a negative spread APR never pays back; a free entry pays back at once", () => {
  const losing = model.calculateEntry({ ...fight, fundingRateA: 0.00001, fundingRateB: 0.0002, aprSpread: -10 }, { sizeUsd: 1400, takerFeePercent: {} });
  assert.equal(losing.payback.current.hours, null);
  const free = model.calculateEntry({ ...fight, bidPriceA: 0.04 }, { sizeUsd: 1400, takerFeePercent: { Binance: 0, Bybit: 0 } });
  assert.equal(free.payback.current.hours, 0);
});

test("a ×1000 contract quotes per 1000 coins, so its quantity is in thousands", () => {
  const pepe = { ...fight, symbolA: "1000PEPE-USDT", multiplierA: 1000, bidPriceA: 10, askPriceA: 10.01, symbolB: "PEPE-USDT", bidPriceB: 0.00999, askPriceB: 0.01 };
  const result = model.calculateEntry(pepe, { sizeUsd: 1000, takerFeePercent: {} });
  close(result.coins, 100_000);
  close(result.legs[0].quantity, 100); // 100 × 1000PEPE
  close(result.legs[1].quantity, 100_000);
  close(result.legs[0].notionalUsd, 1000); close(result.legs[1].notionalUsd, 1000);
});

test("coins set the size at the average entry price per coin, across contract multipliers", () => {
  const pepe = { ...fight, symbolA: "1000PEPE-USDT", multiplierA: 1000, bidPriceA: 10, askPriceA: 10.01, symbolB: "PEPE-USDT", bidPriceB: 0.00999, askPriceB: 0.01 };
  const result = model.calculateEntry(pepe, { sizeUsd: 0, coins: 100_000, takerFeePercent: {} });
  close(result.coins, 100_000);
  close(result.sizeUsd, 1000);
  close(result.legs[0].quantity, 100);
  const bySize = model.calculateEntry(fight, { sizeUsd: 1400, takerFeePercent: {} });
  const byCoins = model.calculateEntry(fight, { sizeUsd: 999, coins: bySize.coins, takerFeePercent: {} });
  close(byCoins.sizeUsd, 1400);
  close(byCoins.payback.days3.dailyUsd, bySize.payback.days3.dailyUsd);
  assert.equal(model.coinName("1000PEPE-USDT", 1000), "PEPE");
  assert.equal(model.coinName("1INCH-USDT", 1), "1INCH");
});

test("payback in payments walks both schedules; a joint payment counts once", () => {
  const now = Date.parse("2026-12-18T20:00:00Z");
  const leg = (next, interval, pay) => ({ nextFundingTime: Date.parse(next), intervalHours: interval, nextPaymentUsd: pay });
  // A pays +3 every 4 h, B pays −0.5 every 2 h: +2.5 at 00:00, −0.5 at 02:00, +2.5 at 04:00…
  const legs = [leg("2026-12-19T00:00:00.003Z", 4, 3), leg("2026-12-19T00:00:00Z", 2, -0.5)];
  assert.deepEqual(model.paybackByPayments(legs, 2, now), { payments: 1, at: Date.parse("2026-12-19T00:00:00Z") });
  assert.deepEqual(model.paybackByPayments(legs, 4.6, now), { payments: 5, at: Date.parse("2026-12-19T08:00:00Z") });
  // 4.5 is reached at 04:00 but lost at 06:00 (4.0); covered for good from 08:00.
  assert.deepEqual(model.paybackByPayments(legs, 4.5, now), { payments: 5, at: Date.parse("2026-12-19T08:00:00Z") });
  assert.deepEqual(model.paybackByPayments(legs, 4, now), { payments: 3, at: Date.parse("2026-12-19T04:00:00Z") });
  assert.deepEqual(model.paybackByPayments(legs, -1, now), { payments: 0, at: now });
  assert.equal(model.paybackByPayments([leg("2026-12-19T00:00:00Z", 8, -1), legs[1]], 1, now), null);
  assert.equal(model.paybackByPayments([{ ...legs[0], intervalHours: null }, legs[1]], 1, now), undefined);
  // A next time already in the past moves on by whole intervals.
  assert.deepEqual(model.paybackByPayments([leg("2026-12-18T12:00:00Z", 4, 3)], 1, now), { payments: 1, at: Date.parse("2026-12-19T00:00:00Z") });
  // OKX on 2026-12-18: OKX −7.88 every 2 h, Binance +16.33 every 4 h. The joint payment covers 4.25,
  // the next OKX one takes it back below; it stays covered only after the 8th cycle (+0.57 each).
  const okx = [leg("2026-12-18T23:00:00Z", 2, -7.88), leg("2026-12-18T23:00:00.004Z", 4, 16.33)];
  assert.deepEqual(model.paybackByPayments(okx, 4.25, now), { payments: 15, at: Date.parse("2026-12-20T03:00:00Z") });
  // Income that never adds up: it touches the costs at the joint payment and then falls away.
  assert.equal(model.paybackByPayments([leg("2026-12-18T23:00:00Z", 2, -9), okx[1]], 4.25, now), null);
  assert.equal(model.formatPayments(1), "1 выплата"); assert.equal(model.formatPayments(3), "3 выплаты");
  assert.equal(model.formatPayments(12), "12 выплат"); assert.equal(model.formatPayments(22), "22 выплаты");
});

test("the short leg is found when the API lists it second", () => {
  const swapped = { ...fight, shortExchange: "Bybit", fundingRateB: 0.0003 };
  const result = model.calculateEntry(swapped, { sizeUsd: 1400, takerFeePercent: {} });
  assert.equal(result.legs[0].exchange, "Bybit");
  assert.equal(result.legs[0].entryPrice, fight.bidPriceB);
});

test("no result without a size or prices", () => {
  assert.equal(model.calculateEntry(fight, { sizeUsd: 0, takerFeePercent: {} }), null);
  assert.equal(model.calculateEntry(fight, { sizeUsd: 0, coins: 0, takerFeePercent: {} }), null);
  assert.equal(model.calculateEntry({ ...fight, bidPriceA: 0 }, { sizeUsd: 100, takerFeePercent: {} }), null);
});

test("amounts and payback are parsed and formatted the Russian way", () => {
  assert.equal(model.parseAmount("1 000,5"), 1000.5);
  assert.equal(model.parseAmount("0"), undefined);
  assert.equal(model.parseAmount("abc"), undefined);
  assert.equal(model.formatPayback(null), "не окупается");
  assert.equal(model.formatPayback(0.5), "< 1 ч");
  assert.equal(model.formatPayback(11.4), "11 ч");
  assert.equal(model.formatPayback(60), "2,5 д");
  assert.equal(model.formatPayback(400), "17 д");
});

const entry = () => model.calculateEntry(fight, { sizeUsd: 1400, takerFeePercent: { Binance: 0.05, Bybit: 0.11 } });

test("isolated liquidation is 1/L minus maintenance away from entry, up for the short and down for the long", () => {
  const result = model.calculateProtection(entry(), { leverage: 5 });
  const [short, long] = result.liquidation;
  assert.equal(short.role, "Short"); close(short.move, 0.19); close(short.price, 0.035 * 1.19);
  assert.equal(long.role, "Long"); close(long.move, -0.19); close(long.price, 0.035 * 0.81);
  close(result.marginPerLegUsd[0], 280); close(result.totalMarginUsd, 560, 4);
});

test("the leg in danger stops at 80% of the way and the other leg takes profit 1% farther", () => {
  const result = model.calculateProtection(entry(), { leverage: 5 });
  // price up: Binance short in danger
  assert.equal(result.up.stop.exchange, "Binance");
  close(result.up.stop.price, 0.035 * (1 + 0.19 * 0.8));
  assert.equal(result.up.takeProfit.exchange, "Bybit");
  close(result.up.takeProfit.price, 0.035 * (1 + 0.19 * 0.8 + 0.01));
  assert.ok(result.up.takeProfit.price > result.up.stop.price);
  // price down: Bybit long in danger, the short's take profit is lower
  assert.equal(result.down.stop.exchange, "Bybit");
  close(result.down.stop.price, 0.035 * (1 - 0.152));
  close(result.down.takeProfit.price, 0.035 * (1 - 0.152 - 0.01));
  assert.ok(result.down.takeProfit.price < result.down.stop.price);
});

test("levels stay in contract units of each exchange", () => {
  const pepe = { ...fight, symbolA: "1000PEPE-USDT", multiplierA: 1000, bidPriceA: 10, askPriceA: 10.01, symbolB: "PEPE-USDT", bidPriceB: 0.00999, askPriceB: 0.01 };
  const result = model.calculateProtection(model.calculateEntry(pepe, { sizeUsd: 1000, takerFeePercent: {} }), { leverage: 10 });
  close(result.liquidation[0].price, 10 * 1.09);
  close(result.up.takeProfit.price, 0.01 * (1 + 0.09 * 0.8 + 0.01), 9);
});

test("leverage outside 1–125 is marked invalid; an empty field is not", () => {
  for (const value of ["0", "0,5", "126", "200", "abc", "-3"]) assert.equal(model.isLeverageInvalid(value), true, value);
  for (const value of ["", " ", "1", "2,5", "125"]) assert.equal(model.isLeverageInvalid(value), false, value);
});

test("leverage outside 1–125 gives no protection; at 1x a short is liquidated only near a doubling", () => {
  assert.equal(model.calculateProtection(entry(), { leverage: 0.5 }), null);
  assert.equal(model.calculateProtection(entry(), { leverage: 200 }), null);
  const one = model.calculateProtection(entry(), { leverage: 1 });
  close(one.liquidation[0].move, 0.99);
  close(one.liquidation[1].move, -0.99);
  assert.equal(model.formatLevel(0.0485534), "0,048553");
});

const levels = (...pairs) => pairs.map(([price, quantity]) => ({ price, quantity }));

test("a size inside the first level fills at the best price without slippage", () => {
  const fill = model.fillPrice(levels([0.035, 50_000], [0.0349, 10_000]), 40_000);
  close(fill.averagePrice, 0.035); close(fill.slippage, 0); close(fill.slippageUsd, 0);
  assert.equal(fill.enough, true); assert.equal(fill.levelsUsed, 1);
});

test("a size across levels fills at the weighted average and reports the slippage", () => {
  // 20 000 at 0.035 and 20 000 at 0.0349 → 0.03495, 0.143% below the best bid
  const fill = model.fillPrice(levels([0.035, 20_000], [0.0349, 30_000]), 40_000);
  close(fill.averagePrice, 0.03495, 9); close(fill.slippage, 0.00005 / 0.035, 9); close(fill.slippageUsd, 2, 9);
  assert.equal(fill.levelsUsed, 2); assert.equal(fill.enough, true);
});

test("a size larger than the book is flagged with the value the book holds", () => {
  const fill = model.fillPrice(levels([0.035, 10_000], [0.0349, 10_000]), 40_000);
  assert.equal(fill.enough, false); close(fill.availableUsd, 699, 6); assert.equal(fill.levelsUsed, 2);
  assert.equal(model.fillPrice([], 10), null);
  assert.equal(model.fillPrice(levels([1, 1]), 0), null);
});

test("books add entry and exit slippage to the costs; the exit takes the other side", () => {
  const books = {
    Binance: { bids: levels([0.035, 20_000], [0.0349, 30_000]), asks: levels([0.03501, 100_000]) },
    Bybit: { bids: levels([0.03499, 100_000]), asks: levels([0.035, 30_000], [0.0351, 30_000]) },
  };
  const input = { sizeUsd: 1400, takerFeePercent: { Binance: 0.05, Bybit: 0.11 } };
  const plain = model.calculateEntry(fight, input);
  const result = model.calculateEntry(fight, { ...input, books });
  const [short, long] = result.legs;
  close(short.entryFill.averagePrice, 0.03495, 9); close(short.exitFill.slippage, 0);
  close(long.entryFill.averagePrice, (30_000 * 0.035 + 10_000 * 0.0351) / 40_000, 9);
  close(result.slippageUsd.entry, 2 + 1, 9); close(result.slippageUsd.exit, 0, 9);
  close(result.costUsd, plain.costUsd + 3, 9);
  assert.equal(plain.slippageUsd, null); assert.equal(plain.legs[0].entryFill, null);
});

test("book levels are per contract unit, like the leg quantity of 1000PEPE", () => {
  const pepe = { ...fight, symbolA: "1000PEPE-USDT", multiplierA: 1000, bidPriceA: 10, askPriceA: 10.01, bidPriceB: 0.00999, askPriceB: 0.01 };
  const result = model.calculateEntry(pepe, { sizeUsd: 1000, takerFeePercent: {}, books: { Binance: { bids: levels([10, 50], [9.9, 100]), asks: levels([10.01, 500]) } } });
  // 100 000 coins = 100 units of 1000PEPE: 50 at 10 and 50 at 9.9
  close(result.legs[0].quantity, 100, 9);
  close(result.legs[0].entryFill.averagePrice, 9.95, 9);
  close(result.slippageUsd.entry, 5, 9);
  assert.equal(result.legs[1].entryFill, null);
});

test("a book that does not cover a leg marks the costs as a lower bound", () => {
  const thin = { Binance: { bids: levels([0.035, 10_000]), asks: levels([0.03501, 100_000]) } };
  const input = { sizeUsd: 1400, takerFeePercent: {} };
  assert.equal(model.calculateEntry(fight, { ...input, books: thin }).bookShortfall, true);
  assert.equal(model.calculateEntry(fight, input).bookShortfall, false);
});

test("book prices replace the snapshot's and the price spread is recomputed per coin", () => {
  // Binance quotes 1000PEPE (1000 coins), Bybit PEPE; Bybit is the short.
  const row = {
    exchangeA: "Binance", exchangeB: "Bybit", multiplierA: 1000, multiplierB: 1, shortExchange: "Bybit",
    bidPriceA: 0.0110, askPriceA: 0.01101, bidPriceB: 0.0000111, askPriceB: 0.0000112,
    priceSpread: 0, priceSpreadPercent: 0,
  };
  const books = {
    Binance: { bids: [{ price: 0.01102, quantity: 5 }], asks: [{ price: 0.01103, quantity: 5 }] },
    Bybit: { bids: [{ price: 0.0000113, quantity: 9 }], asks: [{ price: 0.0000114, quantity: 9 }] },
  };
  const next = model.withBookPrices(row, books);
  assert.equal(next.bidPriceA, 0.01102);
  assert.equal(next.askPriceB, 0.0000114);
  // Short bid 0.0000113 over long ask 0.01103 / 1000 per coin.
  const shortBid = 0.0000113, longAsk = 0.00001103;
  assert.ok(Math.abs(next.priceSpread - (shortBid - longAsk)) < 1e-15);
  assert.ok(Math.abs(next.priceSpreadPercent - 100 * (shortBid - longAsk) / ((shortBid + longAsk) / 2)) < 1e-9);
  assert.equal(row.bidPriceA, 0.0110, "the snapshot row is not changed");
});

test("a leg without a book keeps the snapshot prices, a row without books is returned as is", () => {
  const row = { exchangeA: "Binance", exchangeB: "OKX", multiplierA: 1, multiplierB: 1, bidPriceA: 10, askPriceA: 10.1, bidPriceB: 10.2, askPriceB: 10.3 };
  assert.equal(model.withBookPrices(row, {}), row);
  const next = model.withBookPrices(row, { OKX: { bids: [{ price: 10.25, quantity: 1 }], asks: [{ price: 10.26, quantity: 1 }] }, Binance: { bids: [], asks: [] } });
  assert.equal(next.bidPriceA, 10);
  assert.equal(next.askPriceB, 10.26);
  assert.equal("priceSpread" in next, false);
});

test("each leg keeps the time of its own next payment", () => {
  const legs = model.calculateEntry({ ...fight, nextFundingTimeB: "" }, { sizeUsd: 1400, takerFeePercent: {} }).legs;
  assert.deepEqual(legs.map(({ nextFundingTime }) => nextFundingTime), [Date.parse("2026-12-11T16:00:00.003Z"), null]);
});

test("a long in thousands of coins is sized by its price per coin", () => {
  const pepe = { ...fight, symbolA: "PEPE-USDT", bidPriceA: 0.01, askPriceA: 0.01001, symbolB: "1000PEPE-USDT", multiplierB: 1000, bidPriceB: 9.99, askPriceB: 10 };
  const result = model.calculateEntry(pepe, { sizeUsd: 1000, takerFeePercent: {} });
  close(result.coins, 100_000);
  assert.deepEqual(result.legs.map(({ quantity }) => Math.round(quantity)), [100_000, 100]);
});

test("slippage on the way out adds to the costs from both legs", () => {
  const books = {
    Binance: { bids: levels([0.035, 100_000]), asks: levels([0.03501, 20_000], [0.03511, 30_000]) },
    Bybit: { bids: levels([0.03499, 30_000], [0.03489, 30_000]), asks: levels([0.035, 100_000]) },
  };
  const input = { sizeUsd: 1400, takerFeePercent: {} };
  const result = model.calculateEntry(fight, { ...input, books });
  // 20 000 coins of the short and 10 000 of the long go 0.0001 worse than the best price.
  close(result.slippageUsd.entry, 0, 9); close(result.slippageUsd.exit, 2 + 1, 9);
  close(result.costUsd, model.calculateEntry(fight, input).costUsd + 3, 9);
});

test("book prices give the spread also when the API lists the short first", () => {
  const row = { exchangeA: "Binance", exchangeB: "Bybit", multiplierA: 1000, multiplierB: 1, shortExchange: "Binance",
    bidPriceA: 0.0110, askPriceA: 0.01101, bidPriceB: 0.0000109, askPriceB: 0.0000110, priceSpread: 0, priceSpreadPercent: 0 };
  const next = model.withBookPrices(row, { Binance: { bids: levels([0.0112, 5]), asks: levels([0.01121, 5]) } });
  assert.ok(Math.abs(next.priceSpread - 0.0000002) < 1e-15);
  close(next.priceSpreadPercent, 100 * 0.0000002 / 0.0000111);
});

test("payment counts use Russian plural forms", () => {
  assert.deepEqual([2, 4, 5, 11, 14, 15, 21, 111].map(model.formatPayments),
    ["2 выплаты", "4 выплаты", "5 выплат", "11 выплат", "14 выплат", "15 выплат", "21 выплата", "111 выплат"]);
});

test("the draft for the positions page takes sizes and book prices of the calculated legs, without noise digits", async () => {
  const { positionDraft, signedShare, paybackText } = await import("../../../src/features/terminal/terminalModel.ts");
  const row = { symbol: "PEPE-USDT", shortExchange: "Binance", longExchange: "Bybit" };
  const legs = [
    { role: "Long", quantity: 1234.56789, entryPrice: 2, entryFill: null },
    { role: "Short", quantity: 10, entryPrice: 1, entryFill: { averagePrice: 3449.52482795 } },
  ];
  assert.deepEqual(positionDraft(row, legs), { ...row, shortQuantity: 10, longQuantity: 1234.57, shortEntryPrice: 3449.52, longEntryPrice: 2 });
  assert.equal(positionDraft(row, []).shortQuantity, undefined);
  assert.deepEqual([0.334, -0.3].map(signedShare), ["+33%", "−30%"]);
  assert.equal(paybackText(null), "—");
});
