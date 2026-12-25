import assert from "node:assert/strict";
import test from "node:test";
import * as model from "../../../src/entities/coin/coinIconModel.ts";

test("crypto icons use the API default type", () => {
  assert.equal(model.coinIconUrl("BTC"), "/api/v1/Coins/BTC/icon");
  assert.equal(model.coinIconUrl("BTC", "crypto"), "/api/v1/Coins/BTC/icon");
  assert.equal(model.coinIconUrl("BTC", null), "/api/v1/Coins/BTC/icon");
});

test("TradFi icons pass the asset type", () => {
  assert.equal(model.coinIconUrl("CVX", "stock"), "/api/v1/Coins/CVX/icon?assetType=stock");
  assert.equal(model.coinIconUrl("XAU", "commodity"), "/api/v1/Coins/XAU/icon?assetType=commodity");
});

test("placeholder letter skips the exchange multiplier", () => {
  assert.equal(model.coinInitial("BTC"), "B");
  assert.equal(model.coinInitial("1000PEPE"), "P");
  assert.equal(model.coinInitial("0G"), "G");
  assert.equal(model.coinInitial("42"), "4");
});

test("icon state is remembered per address", () => {
  assert.equal(model.iconState("/a"), "loading");
  model.rememberIconState("/a", "missing");
  assert.equal(model.iconState("/a"), "missing");
  assert.equal(model.iconState("/b"), "loading");
});
