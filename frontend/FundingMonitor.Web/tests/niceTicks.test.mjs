import assert from "node:assert/strict";
import test from "node:test";
import { readFile } from "node:fs/promises";
import ts from "typescript";

const source = await readFile(new URL("../src/features/historical-rates/niceTicks.ts", import.meta.url), "utf8");
const { outputText } = ts.transpileModule(source, {
  compilerOptions: { module: ts.ModuleKind.ESNext, target: ts.ScriptTarget.ES2022 },
});
const { niceTicks } = await import(`data:text/javascript;base64,${Buffer.from(outputText).toString("base64")}`);

test("adds one step when the data touches both bounds", () => {
  assert.deepEqual(niceTicks(-0.02, 0.005), {
    domain: [-0.025, 0.01],
    ticks: [-0.025, -0.02, -0.015, -0.01, -0.005, 0, 0.005, 0.01],
  });
});

test("uses a smaller step when rounding leaves excess space", () => {
  assert.deepEqual(niceTicks(-0.07, 0.31), {
    domain: [-0.1, 0.35],
    ticks: [-0.1, -0.05, 0, 0.05, 0.1, 0.15, 0.2, 0.25, 0.3, 0.35],
  });
});

test("adds padding at zero for data on either side of zero", () => {
  assert.deepEqual(niceTicks(0, 0.24).domain, [-0.05, 0.3]);
  assert.deepEqual(niceTicks(-0.033, 0).domain, [-0.04, 0.01]);
});

test("centers zero on a symmetric scale for all-zero data", () => {
  const { domain, ticks } = niceTicks(0, 0);
  assert(domain[0] < 0);
  assert.equal(domain[0], -domain[1]);
  assert.equal(ticks[Math.floor(ticks.length / 2)], 0);
});
