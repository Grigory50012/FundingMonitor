import assert from "node:assert/strict";
import test from "node:test";
import * as format from "../../../src/features/positions/positionFormat.ts";

const plain = (text) => text.replace(/[\u00a0\u202f]/g, " ");

test("money carries its sign, and under half a cent it has no colour", () => {
  assert.equal(plain(format.signedMoney(1234.5)), "+1 234,50 $");
  assert.equal(plain(format.signedMoney(-0.1)), "−0,10 $");
  assert.equal(plain(format.signedMoney(0)), "0,00 $");
  assert.equal(format.moneyTone(0.01), "var(--tg-positive)");
  assert.equal(format.moneyTone(-0.01), "var(--tg-negative)");
  for (const value of [0.004, -0.004, 0, null]) assert.equal(format.moneyTone(value), undefined, String(value));
});

test("prices keep enough digits for cheap coins, quantities get shorter as they grow", () => {
  assert.deepEqual([46927.123, 140.61234, 0.0112, 0.0000111].map((value) => plain(format.price(value))),
    ["46 927,12", "140,6123", "0,0112", "0,0000111"]);
  assert.deepEqual([1.23456, 12.3456, 1234.56].map((value) => plain(format.quantity(value))), ["1,2346", "12,35", "1 235"]);
});
