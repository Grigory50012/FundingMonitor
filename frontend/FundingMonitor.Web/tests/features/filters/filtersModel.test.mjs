import assert from "node:assert/strict";
import test from "node:test";
import { isSavedFilters, withDefaults, filtersChanged, parseNumericFilters, ASSET_FILTER_OPTIONS, toAssetFilter, assetTypeParam } from "../../../src/features/filters/filtersModel.ts";
import { parseNumeric } from "../../../src/features/filters/numericUnits.ts";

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
  assert.deepEqual(parseNumericFilters({ a: "5", b: "" }, specs, parseNumeric), { values: { a: 5, b: undefined }, valid: true });
  assert.deepEqual(parseNumericFilters({ a: " ", b: "2K" }, specs, parseNumeric), { values: { a: undefined, b: 2000 }, valid: true });
  assert.deepEqual(parseNumericFilters({ a: "5", b: "5%" }, specs, parseNumeric), { values: { a: 5, b: undefined }, valid: false });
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
