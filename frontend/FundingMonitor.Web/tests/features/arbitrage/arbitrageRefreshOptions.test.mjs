import assert from "node:assert/strict";
import test from "node:test";
import { arbitrageRefreshOptions, futuresRefreshOptions, tableVisibility } from "../../../src/features/arbitrage/arbitrageRefreshOptions.ts";

// QueryObserver enables interval timers in a browser environment.
globalThis.window = {};
const { QueryClient, QueryObserver, focusManager } = await import("@tanstack/react-query");
const flush = () => new Promise((resolve) => setImmediate(resolve));

test("a failed futures refresh retries twice and keeps the loaded rows on screen", async (t) => {
  t.mock.timers.enable({ apis: ["Date", "setTimeout", "setInterval"], now: 1_000_000 });
  const client = new QueryClient({ defaultOptions: { queries: { gcTime: Infinity } } });
  focusManager.setFocused(true);
  let calls = 0;
  let failing = false;
  const observer = new QueryObserver(client, {
    ...futuresRefreshOptions(true), queryKey: ["arbitrage", "futures", {}],
    queryFn: async () => {
      calls++;
      if (failing) throw new Error("offline");
      return [{ symbol: "BTC-USDT" }];
    },
  });
  const unsubscribe = observer.subscribe(() => {});
  t.after(() => { unsubscribe(); client.clear(); focusManager.setFocused(undefined); });
  const settle = async () => { for (let i = 0; i < 5; i++) await flush(); };
  await settle();
  assert.equal(calls, 1);

  failing = true;
  t.mock.timers.tick(5_000);
  await settle();
  for (let retry = 0; retry < 2; retry++) { t.mock.timers.tick(2_000); await settle(); }
  const result = observer.getCurrentResult();
  assert.equal(calls, 4);
  assert.equal(result.isError, true);
  assert.equal(result.data[0].symbol, "BTC-USDT");
  assert.deepEqual(tableVisibility(result), { error: true, table: true });
});

test("the futures table is hidden only when nothing was ever loaded", () => {
  assert.deepEqual(tableVisibility({ isError: true, data: undefined }), { error: true, table: false });
  assert.deepEqual(tableVisibility({ isError: false, data: undefined }), { error: false, table: true });
});

async function loadsIn30Seconds(t, options) {
  t.mock.timers.enable({ apis: ["Date", "setTimeout", "setInterval"], now: 1_000_000 });
  const client = new QueryClient({ defaultOptions: { queries: { gcTime: Infinity } } });
  client.mount();
  focusManager.setFocused(true);
  let calls = 0;
  const observer = new QueryObserver(client, { ...options, queryKey: ["arbitrage"], queryFn: async () => ++calls });
  const unsubscribe = observer.subscribe(() => {});
  t.after(() => { unsubscribe(); client.unmount(); client.clear(); focusManager.setFocused(undefined); });
  await flush();
  for (let second = 0; second < 30; second++) { t.mock.timers.tick(1_000); await flush(); }
  focusManager.setFocused(false);
  focusManager.setFocused(true);
  await flush();
  return calls;
}

test("the futures tab polls by itself at the chosen interval", async (t) => {
  assert.equal(await loadsIn30Seconds(t, futuresRefreshOptions(true, 3_000)), 11);
});

test("stopped auto-refresh leaves the futures tab with its first load", async (t) => {
  assert.equal(await loadsIn30Seconds(t, futuresRefreshOptions(false, 3_000)), 1);
});

test("the funding table is refreshed only by the page's timer: neither by the query nor by focus", async (t) => {
  assert.equal(await loadsIn30Seconds(t, arbitrageRefreshOptions(true, 3_000)), 1);
});

test("failures are retried only while auto-refresh is on", () => {
  assert.equal(arbitrageRefreshOptions(true).retry, 2);
  assert.equal(arbitrageRefreshOptions(false).retry, false);
});
