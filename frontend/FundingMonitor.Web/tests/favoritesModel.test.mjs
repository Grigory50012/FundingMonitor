import assert from "node:assert/strict";
import test from "node:test";
import { readFile } from "node:fs/promises";
import ts from "typescript";

const source = await readFile(new URL("../src/features/arbitrage/favoritesModel.ts", import.meta.url), "utf8");
const { outputText } = ts.transpileModule(source, { compilerOptions: { module: ts.ModuleKind.ESNext } });
const model = await import(`data:text/javascript;base64,${Buffer.from(outputText).toString("base64")}`);

test("saved favorites are distinct coin names; anything else reads as none", () => {
  assert.deepEqual(model.parseFavorites(null), []);
  assert.deepEqual(model.parseFavorites('["BTC","ETH","BTC"]'), ["BTC", "ETH"]);
  assert.deepEqual(model.parseFavorites('["BTC", 1, "", null]'), ["BTC"]);
  assert.deepEqual(model.parseFavorites('{"BTC":true}'), []);
  assert.deepEqual(model.parseFavorites("not json"), []);
});

test("toggling adds a coin in order and removes it again", () => {
  const added = model.toggleFavorite(["ETH", "SOL"], "BTC");
  assert.deepEqual(added, ["BTC", "ETH", "SOL"]);
  assert.deepEqual(model.toggleFavorite(added, "ETH"), ["BTC", "SOL"]);
});

test("the favorites filter keeps every exchange pair of a favorite coin and nothing else", () => {
  const rows = [
    { symbol: "BTC-USDT", exchangeA: "Binance" },
    { symbol: "ETH-USDT", exchangeA: "Bybit" },
    { symbol: "BTC-USDT", exchangeA: "OKX" },
  ];
  assert.equal(model.filterFavorites(rows, ["BTC"], false), rows);
  assert.deepEqual(model.filterFavorites(rows, ["BTC"], true).map((row) => row.exchangeA), ["Binance", "OKX"]);
  assert.deepEqual(model.filterFavorites(rows, [], true), []);
  assert.equal(model.coinOf("1000PEPE-USDT"), "1000PEPE");
});
