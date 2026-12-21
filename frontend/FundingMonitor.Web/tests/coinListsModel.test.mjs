import assert from "node:assert/strict";
import test from "node:test";
import { readFile } from "node:fs/promises";
import ts from "typescript";

const source = await readFile(new URL("../src/features/arbitrage/coinListsModel.ts", import.meta.url), "utf8");
const { outputText } = ts.transpileModule(source, { compilerOptions: { module: ts.ModuleKind.ESNext } });
const model = await import(`data:text/javascript;base64,${Buffer.from(outputText).toString("base64")}`);

const rows = [
  { symbol: "BTC-USDT", exchangeA: "Binance" },
  { symbol: "ETH-USDT", exchangeA: "Bybit" },
  { symbol: "BTC-USDT", exchangeA: "OKX" },
  { symbol: "1000PEPE-USDT", exchangeA: "Bybit" },
];
const exchanges = (list) => list.map((row) => `${row.symbol.replace("-USDT", "")}@${row.exchangeA}`);

test("a saved list is distinct coin names; anything else reads as empty", () => {
  assert.deepEqual(model.parseCoinList(null), []);
  assert.deepEqual(model.parseCoinList('["BTC","ETH","BTC"]'), ["BTC", "ETH"]);
  assert.deepEqual(model.parseCoinList('["BTC", 1, "", null]'), ["BTC"]);
  assert.deepEqual(model.parseCoinList('{"BTC":true}'), []);
  assert.deepEqual(model.parseCoinList("not json"), []);
});

test("toggling adds a coin in order and removes it again", () => {
  const added = model.toggleCoin(["ETH", "SOL"], "BTC");
  assert.deepEqual(added, ["BTC", "ETH", "SOL"]);
  assert.deepEqual(model.toggleCoin(added, "ETH"), ["BTC", "SOL"]);
  assert.equal(model.coinOf("1000PEPE-USDT"), "1000PEPE");
});

test("without favorites-only and hidden coins the rows are returned as they are", () => {
  assert.equal(model.filterCoins(rows, { favorites: ["BTC"], hidden: [], favoritesOnly: false }), rows);
});

test("favorites-only keeps every exchange pair of a favorite coin and nothing else", () => {
  assert.deepEqual(exchanges(model.filterCoins(rows, { favorites: ["BTC"], hidden: [], favoritesOnly: true })),
    ["BTC@Binance", "BTC@OKX"]);
  assert.deepEqual(model.filterCoins(rows, { favorites: [], hidden: [], favoritesOnly: true }), []);
});

test("a hidden coin is gone on every exchange, even when it is a favorite", () => {
  assert.deepEqual(exchanges(model.filterCoins(rows, { favorites: [], hidden: ["BTC"], favoritesOnly: false })),
    ["ETH@Bybit", "1000PEPE@Bybit"]);
  assert.deepEqual(exchanges(model.filterCoins(rows, { favorites: ["BTC", "ETH"], hidden: ["BTC"], favoritesOnly: true })),
    ["ETH@Bybit"]);
});
