import assert from "node:assert/strict";
import test from "node:test";
import { parseUsdAmount } from "../../../src/shared/lib/usdAmount.ts";

test("USD amounts accept suffixes, commas, spaces and a dollar sign", () => {
  assert.equal(parseUsdAmount("1000000"), 1_000_000);
  assert.equal(parseUsdAmount("500k"), 500_000);
  assert.equal(parseUsdAmount("1,5M"), 1_500_000);
  assert.equal(parseUsdAmount(" $2m "), 2_000_000);
  assert.equal(parseUsdAmount("1 000 000"), 1_000_000);
  assert.equal(parseUsdAmount("3м"), 3_000_000);
  assert.equal(parseUsdAmount("1млрд"), 1_000_000_000);
  assert.equal(parseUsdAmount("2b"), 2_000_000_000);
  assert.equal(parseUsdAmount("5к"), 5_000);
  assert.equal(parseUsdAmount("0"), 0);
});

test("anything else is not an amount", () => {
  for (const value of ["", "abc", "-1M", "1MM", "1x", "1.2.3"]) assert.equal(parseUsdAmount(value), undefined, value);
});
