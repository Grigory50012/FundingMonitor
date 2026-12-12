import assert from "node:assert/strict";
import test from "node:test";
import { readFile } from "node:fs/promises";
import ts from "typescript";

const source = await readFile(new URL("../src/shared/lib/percent.ts", import.meta.url), "utf8");
const { outputText } = ts.transpileModule(source, {
  compilerOptions: { module: ts.ModuleKind.ESNext, target: ts.ScriptTarget.ES2022 },
});
const { parsePercent } = await import(`data:text/javascript;base64,${Buffer.from(outputText).toString("base64")}`);

test("percents accept a dot or a comma and surrounding spaces", () => {
  assert.equal(parsePercent("5"), 5);
  assert.equal(parsePercent("0,5"), 0.5);
  assert.equal(parsePercent("1.25"), 1.25);
  assert.equal(parsePercent(".5"), 0.5);
  assert.equal(parsePercent("2."), 2);
  assert.equal(parsePercent(" 10 "), 10);
  assert.equal(parsePercent("0"), 0);
});

test("anything else is not a percent", () => {
  for (const value of ["", " ", "-1", "5%", "1e3", "1.2.3", "abc", "1 000"]) {
    assert.equal(parsePercent(value), undefined, value);
  }
});
