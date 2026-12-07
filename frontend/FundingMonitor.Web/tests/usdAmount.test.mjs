import assert from "node:assert/strict";
import test from "node:test";
import { readFile } from "node:fs/promises";
import ts from "typescript";

const source = await readFile(new URL("../src/shared/lib/usdAmount.ts", import.meta.url), "utf8");
const { outputText } = ts.transpileModule(source, {
  compilerOptions: { module: ts.ModuleKind.ESNext, target: ts.ScriptTarget.ES2022 },
});
const { parseUsdAmount } = await import(`data:text/javascript;base64,${Buffer.from(outputText).toString("base64")}`);

test("USD amounts accept suffixes, commas, spaces and a dollar sign", () => {
  assert.equal(parseUsdAmount("1000000"), 1_000_000);
  assert.equal(parseUsdAmount("500k"), 500_000);
  assert.equal(parseUsdAmount("1,5M"), 1_500_000);
  assert.equal(parseUsdAmount(" $2m "), 2_000_000);
  assert.equal(parseUsdAmount("1 000 000"), 1_000_000);
  assert.equal(parseUsdAmount("3м"), 3_000_000);
  assert.equal(parseUsdAmount("1млрд"), 1_000_000_000);
  assert.equal(parseUsdAmount("0"), 0);
});

test("anything else is not an amount", () => {
  for (const value of ["", "abc", "-1M", "1MM", "1x", "1.2.3"]) assert.equal(parseUsdAmount(value), undefined, value);
});
