import assert from "node:assert/strict";
import test from "node:test";
import * as format from "../../../src/shared/lib/money.ts";

const plain = (text) => text.replace(/[\u00a0\u202f]/g, " ");

test("money carries its sign, and under half a cent it has no colour", () => {
  assert.equal(plain(format.signedMoney(1234.5)), "+1 234,50 $");
  assert.equal(plain(format.signedMoney(-0.1)), "−0,10 $");
  assert.equal(plain(format.signedMoney(0)), "0,00 $");
  assert.equal(format.moneyTone(0.01), "var(--tg-positive)");
  assert.equal(format.moneyTone(-0.01), "var(--tg-negative)");
  for (const value of [0.004, -0.004, 0, null]) assert.equal(format.moneyTone(value), undefined, String(value));
});
