import assert from "node:assert/strict";
import test from "node:test";
import { readFile } from "node:fs/promises";
import ts from "typescript";

const source = await readFile(new URL("../src/features/refresh/refreshIntervalModel.ts", import.meta.url), "utf8");
const { outputText } = ts.transpileModule(source, { compilerOptions: { module: ts.ModuleKind.ESNext } });
const model = await import(`data:text/javascript;base64,${Buffer.from(outputText).toString("base64")}`);

test("saved interval is used only when it is one of the offered choices", () => {
  assert.equal(model.parseRefreshInterval(null), 5_000);
  assert.equal(model.parseRefreshInterval("3000"), 3_000);
  assert.equal(model.parseRefreshInterval("30000"), 30_000);
  assert.equal(model.parseRefreshInterval("1000"), 5_000);
  assert.equal(model.parseRefreshInterval("\"3000\""), 5_000);
  assert.equal(model.parseRefreshInterval("not json"), 5_000);
});

test("nothing faster than the backend's 3-second quote refresh is offered", () => {
  assert.ok(Math.min(...model.REFRESH_INTERVALS_MS) >= 3_000);
  assert.ok(model.isRefreshInterval(model.DEFAULT_REFRESH_INTERVAL_MS));
});
