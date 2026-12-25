import assert from "node:assert/strict";
import test from "node:test";
import * as route from "../../../src/widgets/pair-analysis/pairRoute.ts";

test("pair path keeps the row's exchange order and marks the futures tab", () => {
  const pair = { symbol: "FIGHT-USDT", exchangeA: "Binance", exchangeB: "Bybit" };
  assert.equal(route.pairPath(pair), "/pair/FIGHT-USDT/Binance/Bybit");
  assert.equal(route.pairPath(pair, "futures"), "/pair/FIGHT-USDT/Binance/Bybit?tab=futures");
  assert.equal(route.arbitragePath("futures"), "/?tab=futures");
  assert.equal(route.arbitragePath("funding"), "/");
});

test("the pair row is found whichever exchange comes first", () => {
  const rows = [
    { symbol: "FIGHT-USDT", exchangeA: "Binance", exchangeB: "OKX" },
    { symbol: "FIGHT-USDT", exchangeA: "Bybit", exchangeB: "Binance" },
  ];
  assert.equal(route.findPairRow(rows, { symbol: "fight", exchangeA: "binance", exchangeB: "bybit" }), rows[1]);
  assert.equal(route.findPairRow(rows, { symbol: "FIGHT-USDT", exchangeA: "Bybit", exchangeB: "OKX" }), undefined);
  // One shared exchange is not the pair, in either order.
  assert.equal(route.findPairRow(rows.slice(0, 1), { symbol: "FIGHT-USDT", exchangeA: "OKX", exchangeB: "Bybit" }), undefined);
});

test("unknown tabs open funding", () => {
  assert.equal(route.parseTab("futures"), "futures");
  assert.equal(route.parseTab("x"), "funding");
  assert.equal(route.parseTab(null), "funding");
});

test("route state keeps only well-formed legs", () => {
  assert.deepEqual(route.readPairRouteState(null), {});
  assert.deepEqual(route.readPairRouteState({
    short: "Binance", long: 5,
    legs: [{ exchange: "Binance", symbol: "1000PEPE-USDT", intervalHours: 8 }, { symbol: "x" }, "bad"],
  }), {
    short: "Binance", long: undefined,
    legs: [{ exchange: "Binance", symbol: "1000PEPE-USDT", url: undefined, intervalHours: 8 }],
  });
});

test("the pair from the address: coin normalized, exchanges matched case-insensitively", () => {
  assert.deepEqual(route.parsePairParams({ symbol: "fight", exchangeA: "binance", exchangeB: " BYBIT " }),
    { pair: { symbol: "FIGHT-USDT", exchangeA: "Binance", exchangeB: "Bybit" }, valid: true });
  assert.equal(route.parsePairParams({ symbol: "FIGHT", exchangeA: "Binance", exchangeB: "binance" }).valid, false);
  assert.equal(route.parsePairParams({ symbol: "FIGHT", exchangeA: "Binance", exchangeB: "Kraken" }).valid, false);
  assert.equal(route.parsePairParams({ exchangeA: "Binance", exchangeB: "OKX" }).valid, false);
});
