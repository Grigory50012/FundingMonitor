import assert from "node:assert/strict";
import test from "node:test";

// Local-time ticks depend on the zone: fix one with a non-zero offset.
process.env.TZ = "Asia/Tokyo";

const model = await import("../../../src/features/historical-rates/historyChartModel.ts");
const {
  toRateSeries, findPayment, findNearestTime, getUtcTicks, getTimeTicks, getXTicks,
  valueBounds, valueTickDigits, valueAxisWidth, formatDuration,
} = model;

const HOUR = 3_600_000;
const DAY = 24 * HOUR;
const T0 = Date.parse("2026-12-01T00:00:00Z");
const points = (...hours) => hours.map((hour) => ({ ts: T0 + hour * HOUR }));

test("rate series: one exchange, percent, minute-rounded, oldest first, nothing after now", () => {
  const data = [
    { exchange: "Bybit", fundingTime: "2026-12-01T08:00:00.000Z", fundingRate: 0.0002 },
    { exchange: "Binance", fundingTime: "2026-12-01T08:00:00.001Z", fundingRate: 0.0001 },
    { exchange: "Binance", fundingTime: "2026-12-01T00:00:00.002Z", fundingRate: -0.0003 },
    { exchange: "Binance", fundingTime: "2026-12-01T16:00:00Z", fundingRate: 0.0005 },
    { exchange: "Binance", fundingTime: "not a date", fundingRate: 0.0009 },
  ];

  const series = toRateSeries(data, "Binance", T0 + 12 * HOUR);

  assert.deepEqual(series.map(({ ts }) => ts), [T0, T0 + 8 * HOUR]);
  assert.ok(Math.abs(series[0].rate - -0.03) < 1e-12);
  assert.ok(Math.abs(series[1].rate - 0.01) < 1e-12);
});

test("findPayment returns the last point at or before the time", () => {
  const list = points(0, 8, 16);
  assert.equal(findPayment(list, T0 - 1), -1);
  assert.equal(findPayment(list, T0), 0);
  assert.equal(findPayment(list, T0 + 9 * HOUR), 1);
  assert.equal(findPayment(list, T0 + 16 * HOUR), 2);
  assert.equal(findPayment(list, T0 + 99 * HOUR), 2);
  assert.equal(findPayment([], T0), -1);
});

test("findNearestTime looks across every list and prefers the earlier point on a tie", () => {
  assert.equal(findNearestTime([points(0, 8), points(5)], T0 + 6 * HOUR), T0 + 5 * HOUR);
  assert.equal(findNearestTime([points(0, 8)], T0 + 4 * HOUR), T0);
  assert.equal(findNearestTime([points(8), points(0)], T0 + 4 * HOUR), T0);
  assert.equal(findNearestTime([[], []], T0), undefined);
});

test("UTC ticks follow the step and drop labels that would overlap", () => {
  const to = T0 + DAY * 1.015;
  assert.deepEqual(getUtcTicks(T0, to, 4, 1000), [0, 4, 8, 12, 16, 20, 24].map((hour) => T0 + hour * HOUR));
  // 4 hours are ~25 px here: every other tick is dropped.
  assert.deepEqual(getUtcTicks(T0, to, 4, 150), [0, 8, 16, 24].map((hour) => T0 + hour * HOUR));
});

test("local ticks fall on local midnights and keep clear of the plot edges", () => {
  // Midnight in Tokyo (UTC+9) is 15:00 UTC the day before.
  const from = Date.parse("2026-11-24T15:00:00Z");
  const ticks = getTimeTicks(from, from + 7 * DAY, 24, 700);
  assert.deepEqual(ticks, [1, 2, 3, 4, 5, 6].map((day) => from + day * DAY));
});

test("periods up to 3 days use hour ticks, a narrow 3-day chart every 12 hours", () => {
  const from = T0;
  const to = T0 + 3 * DAY;
  assert.deepEqual(getXTicks("3d", 3, from, to, 300), [0, 1, 2, 3, 4, 5, 6].map((half) => T0 + half * 12 * HOUR));
  assert.deepEqual(getXTicks("3d", 3, from, to, 2000), getUtcTicks(from, to, 8, 2000));
  assert.deepEqual(getXTicks("1w", 7, from, to, 2000), getTimeTicks(from, to, 24, 2000));
});

test("value bounds always include zero and skip missing values", () => {
  assert.deepEqual(valueBounds([3, null, 7, undefined]), { min: 0, max: 7 });
  assert.deepEqual(valueBounds([-2, -5]), { min: -5, max: 0 });
  assert.deepEqual(valueBounds([]), { min: 0, max: 0 });
});

test("Y labels get the decimals of the step next to zero", () => {
  assert.equal(valueTickDigits([-0.02, -0.01, 0, 0.01], 2), 2);
  assert.equal(valueTickDigits([0, 0.005, 0.01], 2), 3);
  assert.equal(valueTickDigits([0, 500, 1000], 0), 0);
  assert.equal(valueTickDigits([0, 500, 1000], 2), 2);
  // Only negative values: the step is taken below zero.
  assert.equal(valueTickDigits([-0.0025, 0], 0), 4);
});

test("Y axis is at least 50 px and grows with the longest label", () => {
  assert.equal(valueAxisWidth(["0%", "5%"]), 50);
  assert.equal(valueAxisWidth(["0%", "−15 000%"]), Math.ceil(8 * 6.2) + 10);
});

test("durations to the next payment", () => {
  assert.equal(formatDuration(-5_000), "0м");
  assert.equal(formatDuration(45 * 60_000), "45м");
  assert.equal(formatDuration(2 * HOUR), "2ч");
  assert.equal(formatDuration(90 * 60_000), "1ч 30м");
});

test("interval marks: same minute together, before the period dropped, past the plot at its edge", () => {
  const H = 3_600_000;
  const from = Date.UTC(2026, 11, 12), end = from + 72 * H;
  const groups = model.groupIntervalMarks([
    { exchange: "Bybit", ts: from + 3 * H, fromHours: 1, toHours: 4 },
    { exchange: "Binance", ts: from + 3 * H + 5, fromHours: 1, toHours: 4 },
    { exchange: "OKX", ts: from - H, fromHours: 8, toHours: 4 },
    { exchange: "Binance", ts: end + 2 * H, fromHours: 4, toHours: 1 },
  ], from, end);
  assert.deepEqual(groups.map(({ ts, atEdge, marks }) => [ts, atEdge, marks.length]), [[from + 3 * H, false, 2], [end, true, 1]]);
  assert.deepEqual(model.intervalMarkLines(groups[0]), [{ text: "1ч → 4ч", exchanges: ["Bybit", "Binance"] }]);
  const colorOf = (exchange) => `color-${exchange}`;
  assert.equal(model.intervalMarkColor(groups[0], colorOf), model.INTERVAL_MARK_NEUTRAL);
  assert.equal(model.intervalMarkColor(groups[1], colorOf), "color-Binance");
});

test("special rates: split from regular payments, marked at their minute with a tooltip line", () => {
  // EWY, 15.12: the regular 01:00 payment and a dividend a second later.
  const data = [
    { exchange: "Binance", fundingTime: "2026-12-15T01:00:00.001Z", fundingRate: -0.0001998, isSpecial: false },
    { exchange: "Binance", fundingTime: "2026-12-15T01:00:01.002Z", fundingRate: -0.11567, isSpecial: true },
    { exchange: "Bybit", fundingTime: "2026-12-15T01:00:00Z", fundingRate: 0.0001 },
  ];
  const { regular, special } = model.splitSpecialRates(data);
  assert.deepEqual(regular, [data[0], data[2]]);
  assert.deepEqual(special, [data[1]]);

  const [mark, ...rest] = model.specialRateMarks(special);
  assert.equal(rest.length, 0);
  // At the minute of the regular payment, so the tooltip of that payment shows it.
  assert.equal(mark.ts, Date.parse("2026-12-15T01:00:00Z"));
  assert.equal(mark.exchange, "Binance");
  assert.equal(model.specialRateNote(mark), "разовая −11,57% — событие актива (дивиденд), не фандинг");
});

test("interval labels: neighbours move down a row, distant ones stay on top, near the right edge flip", () => {
  const H = 3_600_000;
  const group = (ts, exchange) => ({ ts, atEdge: false, marks: [{ exchange, ts, fromHours: 4, toHours: 1 }] });
  // BARD: Bybit and OKX switched 4ч → 1ч a few hours apart; a later change is far away.
  const groups = [group(10 * H, "Bybit"), group(11 * H, "OKX"), group(80 * H, "OKX"), group(99 * H, "Bybit")];
  const placements = model.layoutIntervalLabels(groups, {
    xOf: (ts) => ts / H * 10, plotRight: 1000, textWidth: model.intervalLabelWidth,
  });
  assert.deepEqual(placements, [{ flip: false, row: 0 }, { flip: false, row: 1 }, { flip: false, row: 0 }, { flip: true, row: 0 }]);
});

test("payment note: which payment the value comes from and how long it accrued", () => {
  assert.equal(model.paymentNote({ paidAt: "19:00", interval: 1 }), "выплата 19:00 за 1ч");
  assert.equal(model.paymentNote({ paidAt: false, interval: 4 }), "4ч");
  assert.equal(model.paymentNote({ paidAt: "09:00", interval: 2, transition: { fromHours: 4, toHours: 1 } }), "выплата 09:00 за 2ч · переход 4ч → 1ч");
  assert.equal(model.paymentNote({ interval: 2, transition: { fromHours: 4, toHours: 1 } }), "за 2ч · переход 4ч → 1ч");
  assert.equal(model.paymentNote({ paidAt: "19:00", interval: 0.5 }), "выплата 19:00 за 0,5ч");
  assert.equal(model.paymentNote({ paidAt: "19:00", interval: null }), "выплата 19:00");
  assert.equal(model.paymentNote({ interval: null }), null);
});

test("history is kept for the selected exchanges; no selection keeps everything", () => {
  const data = [{ exchange: "Binance" }, { exchange: "Bybit" }, { exchange: "OKX" }];
  assert.deepEqual(model.filterHistoryByExchange(data, ["Binance", "OKX"]), [data[0], data[2]]);
  assert.equal(model.filterHistoryByExchange(data, []), data);
});

test("special rates: oldest first, broken ones dropped, a positive one gets a plus", () => {
  const marks = model.specialRateMarks([
    { exchange: "Binance", fundingTime: "2026-12-16T01:00:00Z", fundingRate: 0.005 },
    { exchange: "Binance", fundingTime: "2026-12-15T01:00:00Z", fundingRate: -0.01 },
    { exchange: "Binance", fundingTime: "bad", fundingRate: 0.01 },
    { exchange: "Binance", fundingTime: "2026-12-15T01:00:00Z", fundingRate: NaN },
  ]);
  assert.deepEqual(marks.map(({ rate }) => rate), [-1, 0.5]);
  assert.match(model.specialRateNote(marks[1]), /^разовая \+0,50% /);
});

test("a flipped interval label takes the space left of its line", () => {
  const group = (ts, atEdge) => ({ ts, atEdge, marks: [{ exchange: "OKX", ts, fromHours: 4, toHours: 1 }] });
  const rows = (...groups) => model.layoutIntervalLabels(groups, { xOf: (ts) => ts, plotRight: 1000, textWidth: () => 60 })
    .map(({ flip, row }) => [flip, row]);
  // The first label covers 854–914, the flipped one 916–976: closer than the gap, so it moves down.
  assert.deepEqual(rows(group(850, false), group(980, false)), [[false, 0], [true, 1]]);
  // From 804–864 it leaves enough room.
  assert.deepEqual(rows(group(800, false), group(980, false)), [[false, 0], [true, 0]]);
});
