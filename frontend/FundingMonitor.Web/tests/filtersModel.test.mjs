import assert from "node:assert/strict";
import test from "node:test";
import { readFile } from "node:fs/promises";
import ts from "typescript";

const source = await readFile(new URL("../src/features/filters/filtersModel.ts", import.meta.url), "utf8");
const { outputText } = ts.transpileModule(source, {
  compilerOptions: { module: ts.ModuleKind.ESNext, target: ts.ScriptTarget.ES2022 },
});
const { isSavedFilters, withDefaults, filtersChanged, parseNumericFilters, ASSET_FILTER_OPTIONS, toAssetFilter, assetTypeParam } = await import(`data:text/javascript;base64,${Buffer.from(outputText).toString("base64")}`);

const defaults = { symbol: "", exchanges: [], minAprPercent: "", sameFundingIntervalOnly: false };

test("saved filters: known keys must have the defaults' types", () => {
  assert.equal(isSavedFilters({ symbol: "BTC", exchanges: ["Binance"], minAprPercent: "5", sameFundingIntervalOnly: true }, defaults), true);
  // A filter added later is missing, an old one is left over: both fine.
  assert.equal(isSavedFilters({ symbol: "BTC", removedFilter: 1 }, defaults), true);
  for (const value of [null, "x", [], { symbol: 5 }, { exchanges: "Binance" }, { exchanges: [1] }, { sameFundingIntervalOnly: "true" }]) {
    assert.equal(isSavedFilters(value, defaults), false, JSON.stringify(value));
  }
});

test("a filter missing from the saved ones gets its default", () => {
  assert.deepEqual(withDefaults({ symbol: "ETH" }, defaults), { ...defaults, symbol: "ETH" });
});

test("filters count as set only when some value differs from its default", () => {
  assert.equal(filtersChanged({ ...defaults }, defaults), false);
  assert.equal(filtersChanged({ ...defaults, extra: "kept" }, defaults), false);
  assert.equal(filtersChanged({ ...defaults, exchanges: ["OKX"] }, defaults), true);
  assert.equal(filtersChanged({ ...defaults, sameFundingIntervalOnly: true }, defaults), true);
});

test("numeric filters: empty means no filter, a filled one must parse", () => {
  const specs = [{ key: "a", unit: "%" }, { key: "b", unit: "$" }];
  const parse = (unit, text) => /^\d+$/.test(text.trim()) ? Number(text) * (unit === "$" ? 1000 : 1) : undefined;

  assert.deepEqual(parseNumericFilters({ a: "5", b: "" }, specs, parse), { values: { a: 5, b: undefined }, valid: true });
  assert.deepEqual(parseNumericFilters({ a: " ", b: "2" }, specs, parse), { values: { a: undefined, b: 2000 }, valid: true });
  assert.deepEqual(parseNumericFilters({ a: "5", b: "x" }, specs, parse), { values: { a: 5, b: undefined }, valid: false });
});

test("asset type filter: segments in order, unknown saved value reads as all, all sends no parameter", () => {
  assert.deepEqual(ASSET_FILTER_OPTIONS.map((option) => option.label), ["Все", "Крипта", "Акции", "Сырьё", "Прочее"]);
  assert.equal(toAssetFilter("stock"), "stock");
  assert.equal(toAssetFilter("bonds"), "all");
  assert.equal(toAssetFilter(undefined), "all");
  assert.equal(assetTypeParam("all"), undefined);
  assert.equal(assetTypeParam("commodity"), "commodity");
});

test("asset type set away from all counts as a filter for «Сбросить»; filters saved before it get all", () => {
  const withAsset = { ...defaults, assetType: "all" };
  assert.equal(filtersChanged({ ...withAsset, assetType: "stock" }, withAsset), true);
  assert.equal(filtersChanged(withDefaults({ symbol: "" }, withAsset), withAsset), false);
});
