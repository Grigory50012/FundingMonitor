import assert from "node:assert/strict";
import test from "node:test";
import * as rowModel from "../../../src/features/arbitrage/arbitrageRowModel.ts";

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
  assert.deepEqual(rowModel.getLeg(funding, "B"), {
    exchange: "OKX", symbol: "PEPE-USDT", multiplier: 1, url: "b", bid: 3, ask: 4, role: "short",
    lastSeenOnUtc: "t2", volume24hUsd: 20, openInterestUsd: 40,
    funding: { rate: 0.02, intervalHours: 4, payments: 6, nextFundingTime: "n2", cap: null, floor: null, held: true },
  });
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
