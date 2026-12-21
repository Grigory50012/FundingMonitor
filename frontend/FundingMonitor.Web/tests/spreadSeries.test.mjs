import assert from "node:assert/strict";
import test from "node:test";
import { readFile } from "node:fs/promises";
import ts from "typescript";

const source = await readFile(new URL("../src/features/historical-rates/spreadSeries.ts", import.meta.url), "utf8");
const { outputText } = ts.transpileModule(source, {
  compilerOptions: { module: ts.ModuleKind.ESNext, target: ts.ScriptTarget.ES2022 },
});
const { buildSpreadSeries, buildCumulativeSeries, buildCumulativeSince, intervalTransitions, paymentIntervals } = await import(`data:text/javascript;base64,${Buffer.from(outputText).toString("base64")}`);

const HOUR = 3_600_000;
const T0 = Date.parse("2026-12-01T00:00:00Z");
const series = (intervalHours, rates, start = T0) => rates.map((rate, index) => ({ ts: start + index * intervalHours * HOUR, rate }));
const close = (actual, expected) => assert.ok(Math.abs(actual - expected) < 1e-9, `${actual} ≠ ${expected}`);

test("same interval: spread is the APR difference at each payment", () => {
  const points = buildSpreadSeries(series(8, [0.01, 0.02, 0.03]), series(8, [0.005, 0.005, 0.005]));

  assert.equal(points.length, 3);
  close(points[0].spread, (0.01 - 0.005) * 3 * 365);
  close(points[2].spread, (0.03 - 0.005) * 3 * 365);
  assert.equal(points[2].short.intervalHours, 8);
});

test("different intervals are annualized per leg and the slower leg is held", () => {
  // Short pays every 8h, long every hour.
  const points = buildSpreadSeries(series(8, [0.08, 0.08]), series(1, Array(9).fill(0.01)));

  assert.equal(points.length, 9);
  for (const point of points) close(point.spread, 0.08 * 3 * 365 - 0.01 * 24 * 365);
  assert.equal(points[5].short.ts, T0);
  assert.equal(points[5].long.ts, T0 + 5 * HOUR);
});

test("legs paying in the same second are matched despite millisecond stamps", () => {
  // FIGHT-USDT on 2026-12-11: Bybit (long) stamped 12:00:00.000, Binance (short) 12:00:00.003.
  const short = series(4, [0.1, 0.23]);
  short[1] = { ...short[1], ts: short[1].ts + 3 };
  const points = buildSpreadSeries(short, series(4, [0.01, 0.13]));

  assert.equal(points.length, 2);
  assert.equal(points[1].ts, T0 + 4 * HOUR);
  close(points[1].spread, (0.23 - 0.13) * 6 * 365);
});

test("the spread starts once both legs have a payment", () => {
  const points = buildSpreadSeries(series(1, [0.01, 0.01, 0.01]), series(1, [0.01], T0 + 2 * HOUR), { short: 1, long: 1 });

  assert.deepEqual(points.map(({ ts }) => ts), [T0 + 2 * HOUR]);
  close(points[0].spread, 0);
});

test("interval change is taken from the gap to the previous payment", () => {
  const short = [...series(4, [0.04, 0.04]), ...series(1, [0.01, 0.01], T0 + 5 * HOUR)];
  assert.deepEqual(paymentIntervals(short), [4, 4, 1, 1]);
});

test("a hole in the history does not stretch the interval", () => {
  const points = [...series(1, [0.01, 0.01]), ...series(1, [0.01, 0.01], T0 + 30 * HOUR)];
  assert.deepEqual(paymentIntervals(points), [1, 1, 1, 1]);
  assert.deepEqual(paymentIntervals([{ ts: T0, rate: 0.01 }], 4), [4]);
  assert.deepEqual(paymentIntervals([{ ts: T0, rate: 0.01 }]), [null]);
});

test("cumulative: short payments add, long payments subtract, from 0 at the period start", () => {
  // Short pays 8h, long hourly; payment at `from` itself is outside the window.
  const points = buildCumulativeSeries(series(8, [0.5, 0.08, 0.08]), series(1, Array(17).fill(0.01)), T0);

  assert.deepEqual(points[0], { ts: T0, total: 0, short: 0, long: 0 });
  assert.equal(points.length, 1 + 16);
  const at8 = points.find(({ ts }) => ts === T0 + 8 * HOUR);
  close(at8.total, 0.08 - 0.08);
  assert.equal(at8.shortPayment, 0.08);
  assert.equal(at8.longPayment, 0.01);
  const last = points.at(-1);
  close(last.short, 0.16);
  close(last.long, 0.16);
  close(last.total, 0);
});

test("cumulative total equals the APR table's Σshort − Σlong", () => {
  const short = series(4, [0.02, -0.01, 0.03, 0.01]);
  const long = series(4, [0.005, 0.005, -0.002, 0.001]);
  const points = buildCumulativeSeries(short, long, T0 - HOUR);

  close(points.at(-1).total, (0.02 - 0.01 + 0.03 + 0.01) - (0.005 + 0.005 - 0.002 + 0.001));
});

test("interval transitions: the one-off payment between two schedules", () => {
  // Binance EWY: 8 h payments, one after 5 h, then hourly (the live interval for the last one).
  assert.deepEqual(intervalTransitions([8, 8, 5], 1), [null, null, { fromHours: 8, toHours: 1 }]);
  assert.deepEqual(intervalTransitions([8, 8, 5, 1, 1]), [null, null, { fromHours: 8, toHours: 1 }, null, null]);
  // A plain switch has no bridging payment, and a hole between equal intervals is no transition.
  assert.deepEqual(intervalTransitions([8, 8, 4, 4]), [null, null, null, null]);
  assert.deepEqual(intervalTransitions([4, 4, 6, 4], 4), [null, null, null, null]);
  assert.deepEqual(intervalTransitions([8, 5], null), [null, null]);
});

test("spread legs carry the transition of their payment", () => {
  const short = [0, 8, 16, 21].map((hour) => ({ ts: hour * HOUR, rate: -0.0173 }));
  const long = [0, 8, 16].map((hour) => ({ ts: hour * HOUR, rate: -2.5 }));
  const points = buildSpreadSeries(short, long, { short: 1, long: 8 });
  const last = points.at(-1);
  assert.equal(last.short.intervalHours, 5);
  assert.deepEqual(last.short.transition, { fromHours: 8, toHours: 1 });
  assert.equal(last.long.transition, null);
});

test("cumulative since an entry inside the period starts at 0 at the entry", () => {
  // Payments every 8 h from T0: the entry at T0 + 9 h counts the 16 h and 24 h payments only.
  const short = series(8, [0.1, 0.1, 0.2, 0.3]);
  const long = series(8, [0.05, 0.05, 0.05, 0.05]);
  const points = buildCumulativeSince(short, long, T0 + 9 * HOUR, T0);
  assert.deepEqual(points.map(({ ts }) => (ts - T0) / HOUR), [9, 16, 24]);
  assert.equal(points[0].total, 0);
  close(points.at(-1).total, 0.2 + 0.3 - 0.1);
});

test("cumulative since an entry before the period starts at the period with what was accrued by then", () => {
  const short = series(8, [0.1, 0.1, 0.2, 0.3]);
  const long = series(8, [0.05, 0.05, 0.05, 0.05]);
  // Entry before the first payment, period from T0 + 12 h: the 0 h and 8 h payments are already in.
  const points = buildCumulativeSince(short, long, T0 - HOUR, T0 + 12 * HOUR);
  assert.deepEqual(points.map(({ ts }) => (ts - T0) / HOUR), [12, 16, 24]);
  close(points[0].total, 0.2 - 0.1);
  assert.equal(points[0].shortPayment, undefined);
  close(points.at(-1).total, 0.7 - 0.2);
});
