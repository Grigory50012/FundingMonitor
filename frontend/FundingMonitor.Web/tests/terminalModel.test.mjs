import assert from "node:assert/strict";
import test from "node:test";
import { readFile } from "node:fs/promises";
import ts from "typescript";

const source = await readFile(new URL("../src/features/terminal/terminalModel.ts", import.meta.url), "utf8");
const { outputText } = ts.transpileModule(source, { compilerOptions: { module: ts.ModuleKind.ESNext } });
const model = await import(`data:text/javascript;base64,${Buffer.from(outputText).toString("base64")}`);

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

test("the next payment adds both legs paying in the same second", () => {
  const result = model.calculateEntry(fight, { sizeUsd: 1400, takerFeePercent: {} });
  assert.equal(result.nextPayment.timeMs, Date.parse("2026-12-11T16:00:00Z"));
  // short receives 0.0264% of 1400, long pays 0.005% of 1400
  close(result.nextPayment.usd, 1400 * (0.000264 - 0.00005));
});

test("payback by current rates and by the 3-day spread; missing history gives null", () => {
  const result = model.calculateEntry(fight, { sizeUsd: 1400, takerFeePercent: { Binance: 0.05, Bybit: 0.11 } });
  close(result.payback.current.dailyUsd, 1400 * 46.9 / 365 / 100);
  close(result.payback.current.hours, result.costUsd / result.payback.current.dailyUsd * 24);
  assert.ok(result.payback.days3.hours < result.payback.current.hours);
  assert.equal(result.payback.days7, null);
});

test("a negative spread APR never pays back; a free entry pays back at once", () => {
  const losing = model.calculateEntry({ ...fight, aprSpread: -10 }, { sizeUsd: 1400, takerFeePercent: {} });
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

test("the short leg is found when the API lists it second", () => {
  const swapped = { ...fight, shortExchange: "Bybit", fundingRateB: 0.0003 };
  const result = model.calculateEntry(swapped, { sizeUsd: 1400, takerFeePercent: {} });
  assert.equal(result.legs[0].exchange, "Bybit");
  assert.equal(result.legs[0].entryPrice, fight.bidPriceB);
});

test("no result without a size or prices", () => {
  assert.equal(model.calculateEntry(fight, { sizeUsd: 0, takerFeePercent: {} }), null);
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

test("leverage outside 1–125 gives no protection; at 1x a short is liquidated only near a doubling", () => {
  assert.equal(model.calculateProtection(entry(), { leverage: 0.5 }), null);
  assert.equal(model.calculateProtection(entry(), { leverage: 200 }), null);
  const one = model.calculateProtection(entry(), { leverage: 1 });
  close(one.liquidation[0].move, 0.99);
  close(one.liquidation[1].move, -0.99);
  assert.equal(model.formatLevel(0.0485534), "0,048553");
});
