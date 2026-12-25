import assert from "node:assert/strict";
import test from "node:test";
import { getArbitrage } from "../../../../src/features/arbitrage/api/getArbitrage.ts";
import { answer } from "../../../support/apiAnswer.mjs";

test("every arbitrage filter reaches the API; zero is a filter, an unset one is not sent", async (t) => {
  const requests = answer(t, { data: [] });
  await getArbitrage({ symbol: "BTC", exchanges: ["Binance", "OKX"], minAprPercent: 0, maxAdversePriceSpreadPercent: 0.5,
    minVolume24hUsd: 1_000_000, assetType: "stock", sameFundingIntervalOnly: true });
  await getArbitrage({ exchanges: [], sameFundingIntervalOnly: false });
  assert.deepEqual(requests.map(({ path, params }) => [path, params]), [
    ["/Arbitrage/funding", { symbol: "BTC", exchanges: "Binance,OKX", minAprPercent: "0", maxAdversePriceSpreadPercent: "0.5",
      minVolume24hUsd: "1000000", assetType: "stock", sameFundingIntervalOnly: "true" }],
    ["/Arbitrage/funding", {}],
  ]);
});

test("the rows are returned as sent; an answer that is not a list reads as empty", async (t) => {
  const rows = [{ symbol: "BTC-USDT" }];
  answer(t, { data: rows });
  assert.equal(await getArbitrage(), rows);
  answer(t, { data: "<html>" });
  assert.deepEqual(await getArbitrage(), []);
});
