import assert from "node:assert/strict";
import test from "node:test";
import { getFundingPair, getPosition, getPositions } from "../../../../src/features/positions/api/positionsApi.ts";
import { answer } from "../../../support/apiAnswer.mjs";

test("a pair not quoted now and a deleted position are null, other failures stay errors", async (t) => {
  const requests = answer(t, { status: 404, data: { title: "Not Found" } });
  const sides = { symbol: "PEPE-USDT", shortExchange: "Binance", longExchange: "Bybit", shortSymbol: "1000PEPE-USDT" };
  assert.equal(await getFundingPair(sides), null);
  assert.equal(await getPosition("p/1"), null);
  assert.deepEqual(requests.map(({ path, params }) => [path, params]), [["/Arbitrage/funding/pair", sides], ["/Positions/p%2F1", {}]]);
  for (const { options } of requests) {
    assert.deepEqual([200, 404, 400, 500].map(options.validateStatus), [true, true, false, false]);
  }
});

test("a found pair, position and list are returned as sent", async (t) => {
  const data = [{ id: "p1" }];
  const requests = answer(t, { data });
  const sides = { symbol: "PEPE-USDT", shortExchange: "Bybit", longExchange: "Binance", longSymbol: "1000PEPE-USDT" };
  assert.equal(await getFundingPair(sides), data);
  assert.equal(await getPosition("p1"), data);
  assert.equal(await getPositions("open"), data);
  assert.deepEqual(requests.map(({ params }) => params), [sides, {}, { status: "open" }]);
});
