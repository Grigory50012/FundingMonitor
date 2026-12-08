import assert from "node:assert/strict";
import test from "node:test";
import { readFile } from "node:fs/promises";
import ts from "typescript";

const source = await readFile(new URL("../src/features/historical-rates/historyRequests.ts", import.meta.url), "utf8");
const { outputText } = ts.transpileModule(source, {
  compilerOptions: { module: ts.ModuleKind.ESNext, target: ts.ScriptTarget.ES2022 },
});
const { loadHistoryPerExchange, requestSymbol, historySince } = await import(`data:text/javascript;base64,${Buffer.from(outputText).toString("base64")}`);

const HOUR = 3_600_000;
const NOW = Date.parse("2026-12-06T00:00:00Z");

// Mimics the API: rows of the requested exchanges, newest first.
function fakeApi(rowsByExchange) {
  const calls = [];
  const load = async (exchanges) => {
    calls.push(exchanges);
    const names = exchanges ?? Object.keys(rowsByExchange);
    return names.flatMap((name) => rowsByExchange[name]).sort((a, b) => b.ts - a.ts);
  };
  return { load, calls };
}

function hourly(exchange, count) {
  return Array.from({ length: count }, (_, index) => ({ exchange, ts: NOW - index * HOUR }));
}

test("each exchange is loaded by its own request", async () => {
  const { load, calls } = fakeApi({ Bybit: hourly("Bybit", 720), OKX: hourly("OKX", 720) });

  const rows = await loadHistoryPerExchange(["Bybit", "OKX"], load);

  assert.deepEqual(calls, [["Bybit"], ["OKX"]]);
  assert.equal(rows.length, 1440);
});

test("history window starts the given number of days back", () => {
  assert.equal(historySince(NOW, 31), "2026-11-05T00:00:00.000Z");
});

test("a single exchange or no exchange filter uses one request", async () => {
  const { load, calls } = fakeApi({ Binance: hourly("Binance", 3) });

  assert.equal((await loadHistoryPerExchange(["Binance"], load)).length, 3);
  assert.equal((await loadHistoryPerExchange(undefined, load)).length, 3);
  assert.deepEqual(calls, [["Binance"], undefined]);
});

test("a failed exchange request fails the whole load", async () => {
  const load = async (exchanges) => {
    if (exchanges[0] === "OKX") throw new Error("OKX failed");
    return [];
  };

  await assert.rejects(loadHistoryPerExchange(["Bybit", "OKX"], load), /OKX failed/);
});

test("each exchange's history is requested under its own symbol", async () => {
  const symbols = { Binance: "1000PEPE-USDT" };
  const requested = [];
  await loadHistoryPerExchange(["Binance", "OKX"], async (exchanges) => {
    requested.push(`${exchanges[0]} ${requestSymbol("PEPE-USDT", symbols, exchanges)}`);
    return [];
  });

  assert.deepEqual(requested.sort(), ["Binance 1000PEPE-USDT", "OKX PEPE-USDT"]);
  // A request for several exchanges at once cannot use one exchange's symbol.
  assert.equal(requestSymbol("PEPE-USDT", symbols, ["Binance", "OKX"]), "PEPE-USDT");
  assert.equal(requestSymbol("PEPE-USDT", symbols, undefined), "PEPE-USDT");
});
