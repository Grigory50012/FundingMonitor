import assert from "node:assert/strict";
import test from "node:test";
import * as sortModel from "../../../src/features/arbitrage/arbitrageSortModel.ts";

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

test("coins sort by name in both directions", () => {
  const rows = [row("ETH-USDT", "x", "y"), row("BTC-USDT", "x", "y"), row("SOL-USDT", "x", "y")];
  const sorted = (direction) => sortModel.groupBySymbol(rows, "aprSpread", { column: "symbol", direction }).map(({ symbol }) => symbol);
  assert.deepEqual(sorted("asc"), ["BTC-USDT", "ETH-USDT", "SOL-USDT"]);
  assert.deepEqual(sorted("desc"), ["SOL-USDT", "ETH-USDT", "BTC-USDT"]);
});
