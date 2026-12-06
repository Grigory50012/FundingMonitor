import assert from "node:assert/strict";
import test from "node:test";
import { readFile } from "node:fs/promises";
import ts from "typescript";

const source = await readFile(new URL("../src/features/historical-rates/spreadSeries.ts", import.meta.url), "utf8");
const { outputText } = ts.transpileModule(source, {
  compilerOptions: { module: ts.ModuleKind.ESNext, target: ts.ScriptTarget.ES2022 },
});
const { buildSpreadSeries, paymentIntervals } = await import(`data:text/javascript;base64,${Buffer.from(outputText).toString("base64")}`);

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
