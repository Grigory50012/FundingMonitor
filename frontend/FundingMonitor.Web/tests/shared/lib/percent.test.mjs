import assert from "node:assert/strict";
import test from "node:test";
import { parsePercent } from "../../../src/shared/lib/percent.ts";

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
