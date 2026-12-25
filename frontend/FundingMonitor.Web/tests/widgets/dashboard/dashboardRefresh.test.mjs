import assert from "node:assert/strict";
import test from "node:test";
import { startDashboardRefresh } from "../../../src/widgets/dashboard/dashboardRefresh.ts";

test("refreshes every interval while visible, at once on return and online, and stops", (t) => {
  t.mock.timers.enable({ apis: ["Date", "setTimeout", "setInterval"], now: 0 });
  globalThis.document = new EventTarget();
  document.visibilityState = "visible";
  globalThis.window = new EventTarget();
  const calls = [];
  const stop = startDashboardRefresh(() => calls.push(Date.now()));
  t.after(() => { stop(); delete globalThis.document; delete globalThis.window; });

  t.mock.timers.tick(4_999);
  assert.deepEqual(calls, []);
  t.mock.timers.tick(1);
  assert.deepEqual(calls, [5_000]);

  document.visibilityState = "hidden";
  t.mock.timers.tick(10_000);
  window.dispatchEvent(new Event("online"));
  assert.deepEqual(calls, [5_000]);
  document.visibilityState = "visible";
  document.dispatchEvent(new Event("visibilitychange"));
  assert.deepEqual(calls, [5_000, 15_000]);
  window.dispatchEvent(new Event("online"));
  assert.deepEqual(calls, [5_000, 15_000, 15_000]);

  stop();
  t.mock.timers.tick(10_000);
  window.dispatchEvent(new Event("online"));
  document.dispatchEvent(new Event("visibilitychange"));
  assert.equal(calls.length, 3);
});

test("the refresh runs at the interval it is given", (t) => {
  t.mock.timers.enable({ apis: ["Date", "setTimeout", "setInterval"], now: 0 });
  globalThis.document = new EventTarget();
  document.visibilityState = "visible";
  globalThis.window = new EventTarget();
  const calls = [];
  const stop = startDashboardRefresh(() => calls.push(Date.now()), 3_000);
  t.after(() => { stop(); delete globalThis.document; delete globalThis.window; });

  t.mock.timers.tick(2_999);
  assert.equal(calls.length, 0);
  t.mock.timers.tick(1);
  assert.equal(calls.length, 1);
  t.mock.timers.tick(6_000);
  assert.equal(calls.length, 3);
});
