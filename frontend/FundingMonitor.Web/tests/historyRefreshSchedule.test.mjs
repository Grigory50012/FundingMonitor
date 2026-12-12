import assert from "node:assert/strict";
import test from "node:test";
import { getHistoryRefreshDelay, getNextHistoryRefreshAt, isHistoryBehind } from "./historyRefreshFixture.mjs";

for (const [now, expected] of [
  ["2026-11-18T12:00:00Z", "2026-11-18T12:01:00Z"],
  ["2026-11-18T12:00:59.999Z", "2026-11-18T12:01:00Z"],
  ["2026-11-18T12:01:00Z", "2026-11-18T13:01:00Z"],
  ["2026-11-18T12:58:00Z", "2026-11-18T13:01:00Z"],
  ["2026-11-18T23:59:59Z", "2026-11-19T00:01:00Z"],
]) {
  test(`next refresh after ${now} is ${expected}`, () => {
    assert.equal(getNextHistoryRefreshAt(Date.parse(now)), Date.parse(expected));
  });
}

const HOUR = 3_600_000;
const payments = (exchange, last, intervalHours, count = 3) =>
  Array.from({ length: count }, (_, index) => ({
    exchange,
    fundingTime: new Date(Date.parse(last) - index * intervalHours * HOUR).toISOString(),
  }));

test("history is behind when an exchange missed a payment it should have published", () => {
  // FIGHT on 2026-12-11: Binance and Bybit were unreachable 18:22–20:06 UTC, the 20:00 payment came at 20:07.
  const history = [...payments("Binance", "2026-12-11T16:00:00.001Z", 4), ...payments("OKX", "2026-12-11T20:00:00Z", 4)];

  assert.equal(isHistoryBehind(history, Date.parse("2026-12-11T20:00:30Z")), false, "within the collection delay");
  assert.equal(isHistoryBehind(history, Date.parse("2026-12-11T20:01:30Z")), true);
  assert.equal(getHistoryRefreshDelay(history, Date.parse("2026-12-11T20:02:00Z")), 60_000);
  const binance = payments("Binance", "2026-12-11T16:00:00.001Z", 4);
  assert.equal(isHistoryBehind(binance, Date.parse("2026-12-12T01:59:00Z")), true);
  assert.equal(isHistoryBehind(binance, Date.parse("2026-12-12T02:00:01Z")), false, "gives up six hours after the missed payment");
});

test("history that has every due payment refreshes hourly", () => {
  const history = [...payments("Binance", "2026-12-11T20:00:00.001Z", 4), ...payments("Bybit", "2026-12-11T20:00:00Z", 4)];
  const now = Date.parse("2026-12-11T20:07:00Z");

  assert.equal(isHistoryBehind(history, now), false);
  assert.equal(getHistoryRefreshDelay(history, now), Date.parse("2026-12-11T21:01:00Z") - now);
});

test("a single payment or a hole longer than 8.5h does not count as an interval", () => {
  const now = Date.parse("2026-12-11T20:30:00Z");
  assert.equal(isHistoryBehind(payments("Binance", "2026-12-11T08:00:00Z", 4, 1), now), false);
  assert.equal(isHistoryBehind(payments("Binance", "2026-12-11T08:00:00Z", 12, 2), now), false);
});
