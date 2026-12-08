import assert from "node:assert/strict";
import test from "node:test";
import { readFile } from "node:fs/promises";
import ts from "typescript";

const source = await readFile(new URL("../src/shared/api/apiErrorModel.ts", import.meta.url), "utf8");
const { outputText } = ts.transpileModule(source, {
  compilerOptions: { module: ts.ModuleKind.ESNext, target: ts.ScriptTarget.ES2022 },
});
const { getApiErrorMessage } = await import(`data:text/javascript;base64,${Buffer.from(outputText).toString("base64")}`);

const axiosError = (data) => ({ message: "Request failed with status code 400", response: { data } });

test("a validation error shows the server's message for the parameter", () => {
  const error = axiosError({
    title: "One or more validation errors occurred.",
    status: 400,
    errors: { exchanges: ["Invalid exchange name: 'Kraken'. Valid values: Binance, Bybit, OKX"] },
  });
  assert.equal(getApiErrorMessage(error, "fallback"), "Invalid exchange name: 'Kraken'. Valid values: Binance, Bybit, OKX");
});

test("a server error shows its title", () => {
  const error = axiosError({ title: "An error occurred while processing your request.", status: 500 });
  assert.equal(getApiErrorMessage(error, "fallback"), "An error occurred while processing your request.");
});

test("without a problem body the transport message or the fallback is used", () => {
  assert.equal(getApiErrorMessage({ message: "Network Error" }, "fallback"), "Network Error");
  assert.equal(getApiErrorMessage(axiosError({ errors: { symbol: [""] } }), "fallback"), "Request failed with status code 400");
  assert.equal(getApiErrorMessage(null, "fallback"), "fallback");
});
