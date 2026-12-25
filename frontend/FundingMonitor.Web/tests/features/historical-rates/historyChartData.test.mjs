import assert from "node:assert/strict";
import test from "node:test";
import { buildHistoryChart, fundingSince } from "../../../src/features/historical-rates/historyChartData.ts";

const HOUR = 3_600_000;
const DAY = 24 * HOUR;
const NOW = Date.parse("2026-12-10T12:30:00Z");
const at = (text) => Date.parse(`2026-12-${text}:00Z`);
const close = (actual, expected) => assert.ok(Math.abs(actual - expected) < 1e-9, `${actual} ≠ ${expected}`);
/** Payments at 00:00, 08:00 and 16:00 UTC, from 7 December. */
const payments = (exchange, fundingRate) => Array.from({ length: 11 }, (_, index) =>
  ({ exchange, fundingRate, fundingTime: new Date(at("07T00:00") + index * 8 * HOUR).toISOString() }));
const history = [...payments("Binance", 0.0003), ...payments("Bybit", 0.0001)];
const chart = (input = {}) => buildHistoryChart({
  data: history, selectedExchanges: ["Bybit", "Binance"], direction: { short: "Binance", long: "Bybit" },
  periodDays: 1, view: "spread", now: NOW, ...input,
});

test("spread view: Short comes first, only payments of the period, annualized by the interval", () => {
  const result = chart();
  assert.deepEqual(result.exchanges, ["Binance", "Bybit"]);
  assert.deepEqual(result.spreadPoints.map(({ ts }) => ts), [at("09T16:00"), at("10T00:00"), at("10T08:00")]);
  for (const { spread } of result.spreadPoints) close(spread, (0.03 - 0.01) * 3 * 365);
  assert.equal(result.pointsInPeriod, 3);
  assert.equal(result.empty, null);
  assert.deepEqual([result.from, result.to], [NOW - DAY, NOW]);
  assert.ok(result.domainEnd > NOW);
});

test("the first payment of the period gets its interval from the payment before the period", () => {
  const result = chart({ view: "exchanges", rangeStart: at("10T07:00") });
  assert.deepEqual(result.series.map((points) => points.map(({ ts }) => ts)), [[at("10T08:00")], [at("10T08:00")]]);
  assert.deepEqual(result.intervals, [[8], [8]]);
});

test("without both legs of a direction the chart shows the exchanges", () => {
  assert.equal(chart({ direction: null }).view, "exchanges");
  assert.equal(chart({ selectedExchanges: ["Binance"] }).view, "exchanges");
  assert.equal(chart({ view: "cumulative" }).view, "cumulative");
});

test("live rates give the spread at now, on their own intervals, and fade after three minutes", () => {
  const currentRates = [
    { exchange: "Binance", rate: 0.05, intervalHours: 4, nextFundingTime: null },
    { exchange: "Bybit", rate: 0.01, intervalHours: 8, nextFundingTime: null },
  ];
  const live = chart({ currentRates, currentUpdatedAt: NOW - 3 * 60_000 });
  assert.equal(live.currentSpread.ts, NOW);
  close(live.currentSpread.spread, 0.05 * 6 * 365 - 0.01 * 3 * 365);
  assert.equal(live.currentStale, false);
  // The live point is inside the Y range, though no payment reached it.
  assert.ok(live.valueDomain[1] >= live.currentSpread.spread);
  assert.equal(chart({ currentRates, currentUpdatedAt: NOW - 3 * 60_000 - 1 }).currentStale, true);
  assert.equal(chart({ currentRates: currentRates.slice(0, 1) }).currentSpread, undefined);
});

test("the average belongs to the spread view and stays inside the Y range", () => {
  const averageSpread = { value: -300, label: "1 день", partial: false };
  assert.equal(chart({ averageSpread }).average, averageSpread);
  assert.ok(chart({ averageSpread }).valueDomain[0] <= -300);
  assert.equal(chart({ averageSpread, view: "cumulative" }).average, null);
  assert.equal(chart({ averageSpread: { ...averageSpread, value: NaN } }).average, null);
});

test("cumulative view starts at zero and adds what the pair earned", () => {
  const points = chart({ view: "cumulative" }).cumulativePoints;
  assert.deepEqual([points[0].ts, points[0].total], [NOW - DAY, 0]);
  close(points.at(-1).total, 3 * (0.03 - 0.01));
});

test("an empty chart says why", () => {
  assert.equal(chart({ data: [] }).empty, "Нет исторических данных для отображения");
  // Both legs have payments, but one of them only before the period.
  const oneLeg = [...payments("Binance", 0.0003), ...payments("Bybit", 0.0001).map((item) => ({ ...item, exchange: "OKX" }))];
  assert.equal(chart({ data: oneLeg }).empty, "Нет данных по обеим биржам за этот период");
  assert.equal(chart({ view: "cumulative", rangeStart: at("10T07:00") }).empty, null);
});

test("right after the entry the chart says there were no payments yet", () => {
  const entry = at("10T10:00");
  const sinceEntry = { view: "cumulative", rangeStart: entry, entryAt: entry };
  assert.equal(chart(sinceEntry).empty, "С входа ещё не было выплат");
  assert.equal(chart({ ...sinceEntry, rangeStart: at("10T07:00"), entryAt: at("10T07:00") }).empty, null);
  // A pair without any history is a different problem.
  assert.equal(chart({ ...sinceEntry, data: [] }).empty, "Нет исторических данных для отображения");
});

test("special rates sit on the line's point of their minute; other exchanges and periods are left out", () => {
  const mark = (exchange, ts) => ({ exchange, ts, rate: -11.57 });
  const specialRates = [mark("Bybit", at("10T00:00")), mark("OKX", at("10T00:00")), mark("Bybit", at("08T00:00"))];
  const [spread, ...rest] = chart({ specialRates }).specialPoints;
  assert.equal(rest.length, 0);
  assert.deepEqual([spread.ts, spread.exchangeIndex], [at("10T00:00"), 1]);
  close(spread.value, 21.9);
  close(chart({ specialRates, view: "exchanges" }).specialPoints[0].value, 0.01);
  close(chart({ specialRates, view: "cumulative" }).specialPoints[0].value, 2 * 0.02);
});

test("the entry is marked unless it is in the future", () => {
  assert.equal(chart({ entryAt: NOW - HOUR }).entryAt, NOW - HOUR);
  assert.equal(chart({ entryAt: NOW + HOUR }).entryAt, null);
});

test("funding since the entry: received on the short minus paid on the long", () => {
  const direction = { short: "Binance", long: "Bybit" };
  close(fundingSince(history, direction, at("09T09:00"), NOW), 3 * 0.02);
  close(fundingSince(history, { short: "Bybit", long: "Binance" }, at("09T09:00"), NOW), -3 * 0.02);
  assert.equal(fundingSince(history, direction, at("10T09:00"), NOW), 0);
  assert.equal(fundingSince(history, null, at("09T09:00"), NOW), null);
});

test("the Y range and the point count follow the view", () => {
  const rare = chart({ data: [...payments("Binance", 0.0003), ...payments("Bybit", -0.02).slice(0, 10)], view: "exchanges" });
  assert.equal(rare.pointsInPeriod, 3);
  assert.ok(rare.valueDomain[0] <= -2 && rare.valueDomain[0] > -4);
  const cumulative = chart({ view: "cumulative" });
  // The start and three payments; 0.06% earned in all.
  assert.equal(cumulative.pointsInPeriod, 4);
  assert.ok(cumulative.valueDomain[1] >= 0.06 && cumulative.valueDomain[1] < 0.1);
  assert.equal(cumulative.plotMiddle, (cumulative.valueDomain[0] + cumulative.valueDomain[1]) / 2);
});
