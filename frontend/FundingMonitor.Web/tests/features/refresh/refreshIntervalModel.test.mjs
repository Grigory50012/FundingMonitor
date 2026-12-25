import assert from "node:assert/strict";
import test from "node:test";
import * as model from "../../../src/features/refresh/refreshIntervalModel.ts";

test("saved interval is used only when it is one of the offered choices", () => {
  assert.equal(model.parseRefreshInterval(null), 5_000);
  assert.equal(model.parseRefreshInterval("3000"), 3_000);
  assert.equal(model.parseRefreshInterval("10000"), 10_000);
  assert.equal(model.parseRefreshInterval("30000"), 30_000);
  assert.equal(model.parseRefreshInterval("1000"), 5_000);
  assert.equal(model.parseRefreshInterval("\"3000\""), 5_000);
  assert.equal(model.parseRefreshInterval("not json"), 5_000);
});

test("nothing faster than the backend's 3-second quote refresh is offered", () => {
  assert.ok(Math.min(...model.REFRESH_INTERVALS_MS) >= 3_000);
  assert.ok(model.isRefreshInterval(model.DEFAULT_REFRESH_INTERVAL_MS));
});
