import assert from "node:assert/strict";
import test from "node:test";
import { getApiErrorMessage } from "../../../src/shared/api/apiErrorModel.ts";

const axiosError = (data, status = 400) => ({ message: `Request failed with status code ${status}`, code: "ERR_BAD_REQUEST", response: { status, data } });

test("a validation error shows the server's message for the parameter", () => {
  const error = axiosError({
    title: "One or more validation errors occurred.",
    status: 400,
    errors: { exchanges: ["Invalid exchange name: 'Kraken'. Valid values: Binance, Bybit, OKX"] },
  });
  assert.equal(getApiErrorMessage(error, "fallback"), "Invalid exchange name: 'Kraken'. Valid values: Binance, Bybit, OKX");
});

test("a server failure shows the page's own text, not the server's English title", () => {
  for (const status of [500, 502, 503]) {
    const error = axiosError({ title: "The service is temporarily unavailable.", detail: "Too slow", status }, status);
    assert.equal(getApiErrorMessage(error, "Не удалось загрузить"), "Не удалось загрузить");
  }
  // The Vite proxy answers 500 with an empty body while the API is down.
  assert.equal(getApiErrorMessage(axiosError("", 500), "Не удалось загрузить"), "Не удалось загрузить");
});

test("an unreachable server shows the page's own text", () => {
  assert.equal(getApiErrorMessage({ message: "Network Error", code: "ERR_NETWORK" }, "fallback"), "fallback");
});

test("without a problem body the transport message or the fallback is used", () => {
  assert.equal(getApiErrorMessage({ message: "Своя ошибка" }, "fallback"), "Своя ошибка");
  assert.equal(getApiErrorMessage(axiosError({ errors: { symbol: [""] } }), "fallback"), "Request failed with status code 400");
  assert.equal(getApiErrorMessage(null, "fallback"), "fallback");
});
