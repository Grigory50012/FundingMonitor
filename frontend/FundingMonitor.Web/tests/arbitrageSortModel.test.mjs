import assert from "node:assert/strict";
import test from "node:test";
import { readFile } from "node:fs/promises";
import ts from "typescript";

const load = async (path) => {
  const source = await readFile(new URL(path, import.meta.url), "utf8");
  const { outputText } = ts.transpileModule(source, {
    compilerOptions: { module: ts.ModuleKind.ESNext, target: ts.ScriptTarget.ES2022 },
  });
  return import(`data:text/javascript;base64,${Buffer.from(outputText).toString("base64")}`);
};
const sortModel = await load("../src/features/arbitrage/arbitrageSortModel.ts");
const rowModel = await load("../src/features/arbitrage/arbitrageRowModel.ts");

const row = (symbol, exchangeA, exchangeB, values = {}) =>
  ({ symbol, exchangeA, exchangeB, aprSpread: 0, priceSpreadPercent: 0, spreadApr3d: null, ...values });
const keys = (groups) => groups.map(({ symbol, best, others }) =>
  [symbol, `${best.exchangeA}/${best.exchangeB}`, ...others.map((item) => `${item.exchangeA}/${item.exchangeB}`)]);

test("header clicks cycle: numbers desc → asc → off, symbol asc → desc → off", () => {
  let sort = { column: "aprSpread", direction: "desc" };
  sort = sortModel.nextSort(sort, "aprSpread");
  assert.deepEqual(sort, { column: "aprSpread", direction: "asc" });
  sort = sortModel.nextSort(sort, "aprSpread");
  assert.deepEqual(sort, { column: "aprSpread", direction: null });
  assert.deepEqual(sortModel.nextSort(sort, "aprSpread"), { column: "aprSpread", direction: "desc" });
  // Another column starts over from its first direction.
  assert.deepEqual(sortModel.nextSort({ column: "aprSpread", direction: "asc" }, "priceSpreadPercent"), { column: "priceSpreadPercent", direction: "desc" });
  assert.deepEqual(sortModel.nextSort({ column: "aprSpread", direction: "desc" }, "symbol"), { column: "symbol", direction: "asc" });
  assert.deepEqual(sortModel.nextSort({ column: "symbol", direction: "asc" }, "symbol"), { column: "symbol", direction: "desc" });
});

test("defaults and saved sorts", () => {
  assert.deepEqual(sortModel.defaultSort(false), { column: "aprSpread", direction: "desc" });
  assert.deepEqual(sortModel.defaultSort(true), { column: "priceSpreadPercent", direction: "desc" });
  assert.equal(sortModel.isSortConfig({ column: "spreadApr3d", direction: null }), true);
  for (const value of [null, "aprSpread", { column: "volume", direction: "asc" }, { column: "aprSpread", direction: "up" }]) {
    assert.equal(sortModel.isSortConfig(value), false, JSON.stringify(value));
  }
});

test("rows without a value go last in either direction", () => {
  const rows = [row("A", "x", "y", { spreadApr3d: null }), row("B", "x", "y", { spreadApr3d: 5 }), row("C", "x", "y", { spreadApr3d: 9 })];
  const sorted = (direction) => [...rows].sort((a, b) => sortModel.compareRows({ column: "spreadApr3d", direction }, a, b)).map(({ symbol }) => symbol);
  assert.deepEqual(sorted("desc"), ["C", "B", "A"]);
  assert.deepEqual(sorted("asc"), ["B", "C", "A"]);
  assert.deepEqual(sorted(null), ["A", "B", "C"]);
});

test("futures rows have no history APR: sorting by it keeps them as they are", () => {
  const futures = [{ symbol: "A", aprSpread: 1, priceSpreadPercent: 1 }, { symbol: "B", aprSpread: 2, priceSpreadPercent: 2 }];
  assert.equal(sortModel.compareRows({ column: "spreadApr3d", direction: "desc" }, futures[0], futures[1]), 0);
});

test("a coin is led by its best pair whatever the sort; groups and other pairs follow the sort", () => {
  const rows = [
    row("ETH-USDT", "Binance", "OKX", { aprSpread: 50, priceSpreadPercent: 0.3 }),
    row("BTC-USDT", "Binance", "Bybit", { aprSpread: 10, priceSpreadPercent: 0.1 }),
    row("ETH-USDT", "Bybit", "OKX", { aprSpread: 80, priceSpreadPercent: -0.2 }),
    row("ETH-USDT", "Binance", "Bybit", { aprSpread: 20, priceSpreadPercent: 0.5 }),
  ];

  // By APR ascending: ETH is still shown by its best APR pair (80), so it goes after BTC (10).
  assert.deepEqual(keys(sortModel.groupBySymbol(rows, "aprSpread", { column: "aprSpread", direction: "asc" })), [
    ["BTC-USDT", "Binance/Bybit"],
    ["ETH-USDT", "Bybit/OKX", "Binance/Bybit", "Binance/OKX"],
  ]);
  // Futures pick the best pair by price spread.
  assert.deepEqual(keys(sortModel.groupBySymbol(rows, "priceSpreadPercent", { column: "priceSpreadPercent", direction: "desc" })), [
    ["ETH-USDT", "Binance/Bybit", "Binance/OKX", "Bybit/OKX"],
    ["BTC-USDT", "Binance/Bybit"],
  ]);
  // Sort off: groups in the order the API sent the coins.
  assert.deepEqual(keys(sortModel.groupBySymbol(rows, "aprSpread", { column: "aprSpread", direction: null })).map(([symbol]) => symbol),
    ["ETH-USDT", "BTC-USDT"]);
});

test("a missing APR never makes a pair the best one", () => {
  const rows = [row("X-USDT", "Binance", "OKX", { aprSpread: null }), row("X-USDT", "Bybit", "OKX", { aprSpread: -5 })];
  const [group] = sortModel.groupBySymbol(rows, "aprSpread", { column: "aprSpread", direction: "desc" });
  assert.equal(group.best.exchangeA, "Bybit");
});

test("legs read A or B of a funding row with role and funding", () => {
  const funding = {
    symbol: "PEPE-USDT", exchangeA: "Binance", exchangeB: "OKX", shortExchange: "OKX", longExchange: "Binance",
    symbolA: "1000PEPE-USDT", symbolB: "PEPE-USDT", multiplierA: 1000, multiplierB: 1,
    exchangeAUrl: "a", exchangeBUrl: "b", bidPriceA: 1, askPriceA: 2, bidPriceB: 3, askPriceB: 4,
    lastSeenOnUtcA: "t1", lastSeenOnUtcB: "t2", volume24hUsdA: 10, volume24hUsdB: 20, openInterestUsdA: 30, openInterestUsdB: 40,
    fundingRateA: 0.01, fundingRateB: 0.02, fundingIntervalHoursA: 8, fundingIntervalHoursB: 4, paymentsA: 3, paymentsB: 6,
    nextFundingTimeA: "n1", nextFundingTimeB: "n2", fundingRateCapA: 0.02, fundingRateCapB: null, fundingRateFloorA: -0.02, fundingRateFloorB: null,
    fundingRateHeldA: false, fundingRateHeldB: true,
  };
  assert.equal(rowModel.isFundingRow(funding), true);
  assert.deepEqual(rowModel.getLeg(funding, "A"), {
    exchange: "Binance", symbol: "1000PEPE-USDT", multiplier: 1000, url: "a", bid: 1, ask: 2, role: "long",
    lastSeenOnUtc: "t1", volume24hUsd: 10, openInterestUsd: 30,
    funding: { rate: 0.01, intervalHours: 8, payments: 3, nextFundingTime: "n1", cap: 0.02, floor: -0.02, held: false },
  });
  assert.equal(rowModel.getLeg(funding, "B").role, "short");
  assert.equal(rowModel.getLeg(funding, "B").funding.payments, 6);
  assert.equal(rowModel.getLeg(funding, "B").funding.held, true);
});

test("futures legs have no funding and no last-seen time", () => {
  const futures = {
    symbol: "X-USDT", exchangeA: "Bybit", exchangeB: "OKX", shortExchange: "Bybit", longExchange: "OKX",
    symbolA: "X-USDT", symbolB: "X-USDT", multiplierA: 1, multiplierB: 1, exchangeAUrl: "a", exchangeBUrl: "b",
    bidPriceA: 1, askPriceA: 1, bidPriceB: 1, askPriceB: 1, volume24hUsdA: null, volume24hUsdB: null, openInterestUsdA: null, openInterestUsdB: null,
  };
  assert.equal(rowModel.isFundingRow(futures), false);
  const leg = rowModel.getLeg(futures, "A");
  assert.equal(leg.funding, null);
  assert.equal(leg.lastSeenOnUtc, null);
  assert.equal(leg.role, "short");
});
