import assert from "node:assert/strict";
import test from "node:test";
import { getHistoryRefreshDelay, getNextHistoryRefreshAt, historyRefreshOptions, isHistoryBehind } from "../../../src/features/historical-rates/historyRefreshSchedule.ts";

// QueryObserver enables interval timers in a browser environment.
globalThis.window = {};
const { QueryClient, QueryObserver, focusManager } = await import("@tanstack/react-query");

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

const flush = () => new Promise((resolve) => setImmediate(resolve));

test("focus refetches after HH:01 but preserves fresh data before that boundary", async (t) => {
  let now = Date.parse("2026-11-18T12:58:00Z");
  t.mock.method(Date, "now", () => now);
  const client = new QueryClient({ defaultOptions: { queries: { gcTime: Infinity } } });
  client.mount();
  t.after(() => { client.unmount(); client.clear(); focusManager.setFocused(undefined); });
  const key = ["historical-rates", "BTC-USDT", "history"];
  const previous = [{ fundingRate: 0.001 }];
  client.setQueryData(key, previous);
  let calls = 0;
  let resolve;
  const observer = new QueryObserver(client, {
    ...historyRefreshOptions,
    queryKey: key,
    queryFn: () => {
      calls++;
      return new Promise((done) => { resolve = done; });
    },
  });
  const unsubscribe = observer.subscribe(() => {});
  t.after(unsubscribe);

  now = Date.parse("2026-11-18T13:00:59Z");
  focusManager.setFocused(false);
  focusManager.setFocused(true);
  await flush();
  assert.equal(calls, 0);

  now = Date.parse("2026-11-18T13:01:00Z");
  focusManager.setFocused(false);
  focusManager.setFocused(true);
  await flush();
  assert.equal(calls, 1);
  assert.equal(observer.getCurrentResult().isFetching, true);
  assert.equal(observer.getCurrentResult().isLoading, false);
  assert.deepEqual(observer.getCurrentResult().data, previous);

  resolve([{ fundingRate: 0.002 }]);
  await flush();
  assert.equal(observer.getCurrentResult().data[0].fundingRate, 0.002);
});

test("polls at HH:01, stays idle between hours, and skips hidden-tab polling", async (t) => {
  t.mock.timers.enable({
    apis: ["Date", "setTimeout", "setInterval"],
    now: Date.parse("2026-11-18T12:00:00Z"),
  });
  const client = new QueryClient({ defaultOptions: { queries: { gcTime: Infinity } } });
  const key = ["historical-rates", "BTC-USDT", "history"];
  client.setQueryData(key, [{ value: 0 }]);
  focusManager.setFocused(true);
  let calls = 0;
  const observer = new QueryObserver(client, {
    ...historyRefreshOptions,
    queryKey: key,
    queryFn: async () => [{ value: ++calls }],
  });
  const unsubscribe = observer.subscribe(() => {});
  t.after(() => {
    unsubscribe();
    client.clear();
    focusManager.setFocused(undefined);
  });

  t.mock.timers.tick(59_999);
  await flush();
  assert.equal(calls, 0);
  t.mock.timers.tick(1);
  await flush();
  assert.equal(calls, 1);
  assert.equal(observer.getCurrentResult().isLoading, false);
  t.mock.timers.tick(3_599_999);
  await flush();
  assert.equal(calls, 1);
  t.mock.timers.tick(1);
  await flush();
  assert.equal(calls, 2);

  focusManager.setFocused(false);
  t.mock.timers.tick(3_600_000);
  await flush();
  assert.equal(calls, 2);
});

test("a failed load is retried after 2, 4 and 8 seconds, never later than 30", () => {
  assert.equal(historyRefreshOptions.retry, 3);
  assert.deepEqual([0, 1, 2, 10].map(historyRefreshOptions.retryDelay), [2_000, 4_000, 8_000, 30_000]);
});

test("a missing payment is asked for every minute; before the first load the refresh is hourly", (t) => {
  const now = Date.parse("2026-12-11T20:02:00Z");
  t.mock.method(Date, "now", () => now);
  const query = (data) => ({ state: { data, dataUpdatedAt: now } });
  const behind = query(payments("Binance", "2026-12-11T16:00:00Z", 4));
  assert.equal(historyRefreshOptions.refetchInterval(behind), 60_000);
  assert.equal(historyRefreshOptions.staleTime(behind), 60_000);
  assert.equal(historyRefreshOptions.refetchInterval(query(undefined)), 59 * 60_000);
});
