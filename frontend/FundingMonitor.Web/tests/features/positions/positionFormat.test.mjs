import assert from "node:assert/strict";
import test from "node:test";
import * as format from "../../../src/features/positions/positionFormat.ts";

const plain = (text) => text.replace(/[\u00a0\u202f]/g, " ");

test("prices keep enough digits for cheap coins, quantities get shorter as they grow", () => {
  assert.deepEqual([46927.123, 140.61234, 0.0112, 0.0000111].map((value) => plain(format.price(value))),
    ["46 927,12", "140,6123", "0,0112", "0,0000111"]);
  assert.deepEqual([1.23456, 12.3456, 1234.56].map((value) => plain(format.quantity(value))), ["1,2346", "12,35", "1 235"]);
});
