import assert from "node:assert/strict";
import test from "node:test";
import { calculateAprStats } from "../../../src/features/historical-rates/aprStats.ts";

const HOUR = 3_600_000;
const PERIODS = [{ label: "1 день", days: 1 }, { label: "7 дней", days: 7 }, { label: "30 дней", days: 30 }];
// 10:40 UTC — the time of day at which the calendar-day calculation was most wrong.
const NOW = Date.parse("2026-12-06T10:40:00Z");

function payments(exchange, intervalHours, count, rate = 0.0001, start = Date.parse("2026-12-06T10:00:00Z")) {
  return Array.from({ length: count }, (_, index) => ({
    exchange,
    fundingRate: typeof rate === "function" ? rate(index) : rate,
    fundingTime: new Date(start - index * intervalHours * HOUR).toISOString(),
  }));
}

const stat = (stats, exchange, label) => stats.find((item) => item.exchange === exchange && item.period === label);

test("1 day is the last 24 hours, not the current UTC calendar day", () => {
  const stats = calculateAprStats(payments("Bybit", 1, 24 * 40), PERIODS, NOW);
  const day = stat(stats, "Bybit", "1 день");

  assert.equal(day.paymentsCount, 24);
  assert.ok(Math.abs(day.totalFundingRatePercent - 0.24) < 1e-9);
  assert.ok(Math.abs(day.apr - 0.24 * 365) < 1e-9);
  assert.equal(day.partial, false);
});

test("windows are rolling for every period and interval", () => {
  const stats = calculateAprStats([
    ...payments("Binance", 4, 6 * 40),
    ...payments("OKX", 8, 3 * 40),
  ], PERIODS, NOW);

  assert.equal(stat(stats, "Binance", "1 день").paymentsCount, 6);
  assert.equal(stat(stats, "Binance", "7 дней").paymentsCount, 42);
  assert.equal(stat(stats, "Binance", "30 дней").paymentsCount, 180);
  assert.equal(stat(stats, "OKX", "1 день").paymentsCount, 3);
  assert.equal(stat(stats, "OKX", "30 дней").paymentsCount, 90);
  // Same rate per payment: APR scales with payment frequency.
  assert.ok(Math.abs(stat(stats, "Binance", "30 дней").apr - 0.01 * 6 * 365) < 1e-9);
  assert.ok(Math.abs(stat(stats, "OKX", "30 дней").apr - 0.01 * 3 * 365) < 1e-9);
});

test("a payment exactly at the window start is excluded, one at now is included", () => {
  const rows = [
    { exchange: "Bybit", fundingRate: 0.001, fundingTime: new Date(NOW).toISOString() },
    { exchange: "Bybit", fundingRate: 0.5, fundingTime: new Date(NOW - 24 * HOUR).toISOString() },
    { exchange: "Bybit", fundingRate: 0.5, fundingTime: new Date(NOW + HOUR).toISOString() },
  ];
  const day = stat(calculateAprStats(rows, PERIODS, NOW), "Bybit", "1 день");

  assert.equal(day.paymentsCount, 1);
  assert.ok(Math.abs(day.totalFundingRatePercent - 0.1) < 1e-9);
});

test("short history is flagged as partial with the covered days", () => {
  // OKX hourly backfill of 100 payments ≈ 4.2 days.
  const stats = calculateAprStats(payments("OKX", 1, 100), PERIODS, NOW);

  assert.equal(stat(stats, "OKX", "1 день").partial, false);
  const month = stat(stats, "OKX", "30 дней");
  assert.equal(month.partial, true);
  assert.equal(month.paymentsCount, 100);
  assert.ok(Math.abs(month.coveredDays - (99 * HOUR + 40 * 60_000) / (24 * HOUR)) < 1e-9);
});

test("interval changes are summed by actual payments", () => {
  // 4h payments before, hourly payments in the last 12 hours.
  const hourly = payments("OKX", 1, 12, -0.002);
  const fourHourly = payments("OKX", 4, 3, -0.001, Date.parse("2026-12-05T22:00:00Z"));
  const day = stat(calculateAprStats([...hourly, ...fourHourly], PERIODS, NOW), "OKX", "1 день");

  assert.equal(day.paymentsCount, 15);
  assert.ok(Math.abs(day.totalFundingRatePercent - (-0.2 * 12 - 0.1 * 3)) < 1e-9);
});

test("exchanges without payments in the window produce no row", () => {
  const old = payments("Binance", 8, 3, 0.0001, NOW - 3 * 24 * HOUR);
  const stats = calculateAprStats(old, PERIODS, NOW);

  assert.equal(stat(stats, "Binance", "1 день"), undefined);
  assert.equal(stat(stats, "Binance", "7 дней").paymentsCount, 3);
});

test("average is per payment; a covered window reports its full length", () => {
  const day = stat(calculateAprStats(payments("Bybit", 8, 30, (index) => index === 0 ? 0.0004 : 0.0001), PERIODS, NOW), "Bybit", "1 день");
  assert.equal(day.paymentsCount, 3);
  assert.ok(Math.abs(day.avgFundingRatePercent - 0.02) < 1e-9);
  assert.equal(day.coveredDays, 1);
});

test("a single payment covers the day it was made in, but not a week", () => {
  const stats = calculateAprStats(payments("OKX", 8, 1, 0.0001, NOW - 17 * HOUR), PERIODS, NOW);
  assert.equal(stat(stats, "OKX", "1 день").partial, false);
  assert.equal(stat(stats, "OKX", "7 дней").partial, true);
});

test("a gap longer than the exchange's own interval makes the window partial", () => {
  // Hourly payments that begin 4 h 20 min into the day: four of them are missing.
  assert.equal(stat(calculateAprStats(payments("OKX", 1, 20), PERIODS, NOW), "OKX", "1 день").partial, true);
  assert.equal(stat(calculateAprStats(payments("OKX", 8, 3), PERIODS, NOW), "OKX", "1 день").partial, false);
});
