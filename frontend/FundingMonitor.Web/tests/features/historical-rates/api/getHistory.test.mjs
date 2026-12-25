import assert from "node:assert/strict";
import test from "node:test";
import { getHistory } from "../../../../src/features/historical-rates/api/getHistory.ts";
import { answer } from "../../../support/apiAnswer.mjs";

test("history is asked for a symbol, exchanges and a start; an answer that is not a list reads as empty", async (t) => {
  const requests = answer(t, { data: "<html>" });
  assert.deepEqual(await getHistory({ symbol: "1000PEPE-USDT", exchanges: ["Binance"], from: "2026-12-01T00:00:00.000Z" }), []);
  assert.deepEqual(requests[0].params, { symbol: "1000PEPE-USDT", exchanges: "Binance", from: "2026-12-01T00:00:00.000Z" });
});

test("the payments are returned as sent; without exchanges and a start only the symbol is asked", async (t) => {
  const rows = [{ exchange: "Binance" }];
  const requests = answer(t, { data: rows });
  assert.equal(await getHistory({ symbol: "BTC-USDT", exchanges: [] }), rows);
  assert.deepEqual(requests[0].params, { symbol: "BTC-USDT" });
});
