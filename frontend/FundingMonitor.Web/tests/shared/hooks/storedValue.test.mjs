import assert from "node:assert/strict";
import test from "node:test";
import { createStoredValue } from "../../../src/shared/hooks/storedValue.ts";

function useStorage(t, storage) {
  const original = Object.getOwnPropertyDescriptor(globalThis, "localStorage");
  Object.defineProperty(globalThis, "localStorage", { value: storage, configurable: true });
  t.after(() => original ? Object.defineProperty(globalThis, "localStorage", original) : delete globalThis.localStorage);
}
const parse = (raw) => raw == null ? 5 : JSON.parse(raw);

test("a value is read once, saved as JSON and returned", (t) => {
  const saved = new Map([["key", "3"]]);
  useStorage(t, { getItem: (key) => saved.get(key) ?? null, setItem: (key, value) => saved.set(key, value) });
  const value = createStoredValue("key", parse);
  assert.equal(value.get(), 3);
  value.set(10);
  assert.equal(value.get(), 10);
  assert.equal(saved.get("key"), "10");
  assert.equal(createStoredValue("key", parse).get(), 10);
});

test("with the browser storage disabled the default is used and a change lasts until reload", (t) => {
  const denied = () => { throw new Error("SecurityError"); };
  useStorage(t, { getItem: denied, setItem: denied });
  const value = createStoredValue("key", parse);
  assert.equal(value.get(), 5);
  value.set(10);
  assert.equal(value.get(), 10);
});
