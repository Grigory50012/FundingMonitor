import assert from "node:assert/strict";
import test from "node:test";
import * as model from "../../../src/widgets/pair-analysis/pairAnalysisModel.ts";

const MINUTE = 60_000;
const HOUR = 60 * MINUTE;
const T0 = Date.parse("2026-12-01T00:00:00Z");
const minutes = (...hours) => hours.map((hour) => (T0 + hour * HOUR) / MINUTE);
const payments = (exchange, ...hours) => hours.map((hour) => ({ exchange, fundingTime: new Date(T0 + hour * HOUR).toISOString() }));

test("payment minutes: one exchange, unique, oldest first, nothing after now", () => {
  const history = [
    ...payments("Bybit", 8, 0),
    { exchange: "bybit", fundingTime: new Date(T0 + 8 * HOUR + 1).toISOString() },
    ...payments("Bybit", 16),
    ...payments("OKX", 4),
  ];
  assert.deepEqual(model.paymentMinutes(history, "Bybit", T0 + 12 * HOUR), minutes(0, 8));
});

test("an interval change counts once two gaps in a row confirm it", () => {
  const changes = model.intervalChanges(minutes(0, 8, 16, 24, 28, 32, 36), T0);
  assert.deepEqual(changes, [{ ts: T0 + 24 * HOUR, fromMinutes: 480, toMinutes: 240, announced: false }]);
});

test("a single missing payment is not an interval change", () => {
  assert.deepEqual(model.intervalChanges(minutes(0, 8, 16, 32, 40, 48), T0), []);
});

test("changes before the period are left out", () => {
  assert.deepEqual(model.intervalChanges(minutes(0, 8, 16, 24, 28, 32, 36), T0 + 30 * HOUR), []);
});

test("history legs: Short then Long, interval from the live row, link fallbacks", () => {
  const history = [...payments("Bybit", 0, 8, 16), ...payments("OKX", 0, 4, 8, 12, 16)];
  const legs = model.buildHistoryLegs({
    direction: { short: "Bybit", long: "OKX" },
    live: [{ exchange: "Bybit", symbol: "FIGHT-USDT", url: "https://bybit/live", intervalHours: 8, nextFundingTime: null }],
    saved: [{ exchange: "OKX", url: "" }],
    history,
    symbol: "FIGHT-USDT",
    periodStart: T0,
    now: T0 + 17 * HOUR,
  });

  assert.deepEqual(legs.map(({ role, exchange }) => [role, exchange]), [["Short", "Bybit"], ["Long", "OKX"]]);
  assert.equal(legs[0].url, "https://bybit/live");
  assert.equal(legs[0].intervalHours, 8);
  // No live or saved interval and link: the gap between the last payments and the exchange's trade page.
  assert.equal(legs[1].intervalHours, 4);
  assert.equal(legs[1].url, "https://www.okx.com/en/trade-swap/fight-usdt-swap");
  assert.deepEqual(legs[1].intervalChanges, []);
});

test("confirmed interval: the last gap two gaps in a row agree on", () => {
  assert.equal(model.confirmedInterval(minutes(0, 8, 16, 24, 29)), 480);
  assert.equal(model.confirmedInterval(minutes(0, 8, 16, 17, 18)), 60);
  assert.equal(model.confirmedInterval(minutes(0, 8)), undefined);
});

test("an announced change starts from the schedule, not a transitional gap", () => {
  // Binance EWY: 8 h payments, then 00:00 five hours after 19:00, then hourly from 01:00.
  const [leg] = model.buildHistoryLegs({
    direction: { short: "Binance", long: "Bybit" },
    live: [{ exchange: "Binance", symbol: "X-USDT", url: "u", intervalHours: 1, nextFundingTime: new Date(T0 + 30 * HOUR).toISOString() }],
    saved: undefined,
    history: payments("Binance", 0, 8, 16, 24, 29),
    symbol: "X-USDT",
    periodStart: T0,
    now: T0 + 29.5 * HOUR,
  });
  // 01:00 is already on the hourly schedule, so it starts after 00:00, where history would confirm it.
  assert.deepEqual(leg.intervalChanges, [{ ts: T0 + 29 * HOUR, fromMinutes: 480, toMinutes: 60, announced: true }]);
});

test("the first payment on a longer interval and the reported next one confirm the change", () => {
  // OKX NES: hourly until 19:00, then 23:00, and the exchange reports 4 h with 03:00 next.
  const leg = (paid, next) => model.buildHistoryLegs({
    direction: { short: "OKX", long: "Bybit" },
    live: [{ exchange: "OKX", symbol: "NES-USDT", url: "u", intervalHours: 4, nextFundingTime: new Date(T0 + next * HOUR).toISOString() }],
    saved: undefined,
    history: payments("OKX", ...paid),
    symbol: "NES-USDT",
    periodStart: T0,
    now: T0 + paid.at(-1) * HOUR + 30 * MINUTE,
  })[0];
  const change = { ts: T0 + 19 * HOUR, fromMinutes: 60, toMinutes: 240 };
  assert.deepEqual(leg([16, 17, 18, 19], 23).intervalChanges, [{ ...change, announced: true }]);
  assert.deepEqual(leg([16, 17, 18, 19, 23], 27).intervalChanges, [{ ...change, announced: false }]);
  assert.deepEqual(leg([16, 17, 18, 19, 23, 27], 31).intervalChanges, [{ ...change, announced: false }]);
});

test("a missed payment is not announced as a change when the schedule stays", () => {
  const [leg] = model.buildHistoryLegs({
    direction: { short: "Binance", long: "Bybit" },
    live: [{ exchange: "Binance", symbol: "X-USDT", url: "u", intervalHours: 8, nextFundingTime: new Date(T0 + 40 * HOUR).toISOString() }],
    saved: undefined,
    history: payments("Binance", 0, 8, 16, 32),
    symbol: "X-USDT",
    periodStart: T0,
    now: T0 + 33 * HOUR,
  });
  assert.deepEqual(leg.intervalChanges, []);
});

test("an interval the exchange reports before any payment is an announced change", () => {
  const [leg] = model.buildHistoryLegs({
    direction: { short: "Binance", long: "OKX" },
    live: [{ exchange: "Binance", symbol: "X-USDT", url: "u", intervalHours: 4, nextFundingTime: new Date(T0 + 24 * HOUR).toISOString() }],
    saved: undefined,
    history: payments("Binance", 0, 8, 16),
    symbol: "X-USDT",
    periodStart: T0,
    now: T0 + 17 * HOUR,
  });
  assert.equal(leg.intervalHours, 4);
  assert.deepEqual(leg.intervalChanges, [{ ts: T0 + 24 * HOUR, fromMinutes: 480, toMinutes: 240, announced: true }]);
});

test("no direction, no legs", () => {
  assert.deepEqual(model.buildHistoryLegs({ direction: null, live: [], saved: [], history: [], symbol: "X-USDT", periodStart: 0, now: 0 }), []);
});

test("intervals by exchange skip legs without one", () => {
  assert.deepEqual(model.intervalHoursByExchange([
    { role: "Short", exchange: "Bybit", intervalHours: 8, intervalChanges: [] },
    { role: "Long", exchange: "OKX", intervalChanges: [] },
  ]), { Bybit: 8 });
});

test("live rate of an exchange comes from any row of the coin, in percent", () => {
  const rows = [
    { symbol: "ETH-USDT", exchangeA: "Bybit", exchangeB: "OKX", fundingRateA: 0.9, fundingRateB: 0.9 },
    { symbol: "FIGHT-USDT", exchangeA: "OKX", exchangeB: "Bybit", fundingRateA: 0.0002, fundingRateB: -0.0001,
      fundingIntervalHoursA: 4, fundingIntervalHoursB: 8, nextFundingTimeA: "bad", nextFundingTimeB: new Date(T0).toISOString() },
  ];
  const rates = model.currentRates(rows, "FIGHT-USDT", ["Bybit", "OKX", "Binance"]);
  assert.deepEqual(rates.map(({ exchange, intervalHours, nextFundingTime }) => [exchange, intervalHours, nextFundingTime]),
    [["Bybit", 8, T0], ["OKX", 4, null]]);
  assert.ok(Math.abs(rates[0].rate - -0.01) < 1e-12);
  assert.ok(Math.abs(rates[1].rate - 0.02) < 1e-12);
});

test("period average is Short − Long of the APR table, partial if either leg is", () => {
  const stats = [
    { exchange: "Bybit", period: "1 день", apr: 50, totalFundingRatePercent: 0.2, partial: false },
    { exchange: "OKX", period: "1 день", apr: 20, totalFundingRatePercent: 0.05, partial: true },
    { exchange: "Bybit", period: "3 дня", apr: 999, totalFundingRatePercent: 9, partial: false },
  ];
  const average = model.periodAverage(stats, "1 день", { short: "bybit", long: "OKX" });
  assert.equal(average.value, 30);
  assert.ok(Math.abs(average.total - 0.15) < 1e-12);
  assert.equal(average.partial, true);
  assert.equal(model.periodAverage(stats, "3 дня", { short: "Bybit", long: "OKX" }), null);
  assert.equal(model.periodAverage(stats, "1 день", null), null);
});

test("direction and exchange symbols come from the live row, else from the opened row", () => {
  const row = { shortExchange: "OKX", longExchange: "Bybit", exchangeA: "OKX", exchangeB: "Bybit", symbolA: "PEPE-USDT", symbolB: "1000PEPE-USDT" };
  const state = { short: "Bybit", long: "OKX", legs: [{ exchange: "Bybit", symbol: "1000PEPE-USDT" }, { exchange: "OKX" }] };

  assert.deepEqual(model.resolveDirection(row, state), { short: "OKX", long: "Bybit" });
  assert.deepEqual(model.resolveDirection(undefined, state), { short: "Bybit", long: "OKX" });
  assert.equal(model.resolveDirection(undefined, {}), null);
  assert.deepEqual(model.symbolsByExchange(row, state.legs), { OKX: "PEPE-USDT", Bybit: "1000PEPE-USDT" });
  assert.deepEqual(model.symbolsByExchange(undefined, state.legs), { Bybit: "1000PEPE-USDT" });
});

test("fallback trade links", () => {
  assert.equal(model.fallbackTradeUrl("Binance", "FIGHT-USDT"), "https://www.binance.com/en/futures/FIGHTUSDT");
  assert.equal(model.fallbackTradeUrl("Bybit", "FIGHT-USDT"), "https://www.bybit.com/trade/usdt/FIGHTUSDT");
  assert.equal(model.fallbackTradeUrl("Binance", "weird"), undefined);
  assert.equal(model.fallbackTradeUrl("Kraken", "FIGHT-USDT"), undefined);
});

test("interval marks come from the legs, or from each exchange's payments without a direction", () => {
  const history = [...payments("Binance", 0, 8, 16, 24, 25, 26), ...payments("Bybit", 0, 8, 16, 24)];
  const legs = [{ role: "Short", exchange: "Binance", intervalChanges: [{ ts: T0, fromMinutes: 480, toMinutes: 240, announced: true }] }];
  assert.deepEqual(model.intervalMarks({ legs, history, exchanges: ["Binance", "Bybit"], periodStart: T0, now: T0 + 27 * HOUR }),
    [{ exchange: "Binance", ts: T0, fromHours: 8, toHours: 4 }]);
  assert.deepEqual(model.intervalMarks({ legs: [], history, exchanges: ["Binance", "Bybit"], periodStart: T0, now: T0 + 27 * HOUR }),
    [{ exchange: "Binance", ts: T0 + 24 * HOUR, fromHours: 8, toHours: 1 }]);
});

test("the average since the entry annualizes the funding earned over the days since it", () => {
  const entry = Date.parse("2026-12-11T15:56:00Z");
  const average = model.averageSince(1.7, entry, entry + 10 * 86_400_000);
  assert.ok(Math.abs(average.value - 1.7 * 36.5) < 1e-9);
  assert.equal(average.total, 1.7);
  assert.equal(average.fromEntry, true);
  assert.equal(model.averageSince(null, entry, entry + 1000), null);
  assert.equal(model.averageSince(1, entry, entry), null);
});

test("live legs take each exchange's own side of the row", () => {
  const row = {
    exchangeA: "Binance", symbolA: "1000PEPE-USDT", exchangeAUrl: "a", fundingIntervalHoursA: 8, nextFundingTimeA: "n1",
    exchangeB: "OKX", symbolB: "PEPE-USDT", exchangeBUrl: "b", fundingIntervalHoursB: 4, nextFundingTimeB: "n2",
  };
  assert.deepEqual(model.liveLegs(row), [
    { exchange: "Binance", symbol: "1000PEPE-USDT", url: "a", intervalHours: 8, nextFundingTime: "n1" },
    { exchange: "OKX", symbol: "PEPE-USDT", url: "b", intervalHours: 4, nextFundingTime: "n2" },
  ]);
  assert.deepEqual(model.liveLegs(undefined), []);
});
