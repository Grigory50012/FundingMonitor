import assert from "node:assert/strict";
import test from "node:test";
import { orientShortFirst, dailyFundingPercent, fundingEffect, formatTimeUntil, aprBreakdown, staleAge, formatAge, morePairsLabel, zoneLabel, isSelectedPair, pairSignals, formatUsdCompact, liquidityCaption, formatRateLimit, atRateLimit, legMark, priceSamples, delistingSignal } from "../../../src/features/arbitrage/arbitrageTableModel.ts";

// 1000XEC from the API: Binance is A (long), Bybit is B (short).
const row = {
  symbol: "XEC-USDT", exchangeA: "Binance", exchangeB: "Bybit",
  symbolA: "1000XEC-USDT", symbolB: "1000XEC-USDT", multiplierA: 1000, multiplierB: 1000,
  bidPriceA: 0.005111, askPriceA: 0.005112, bidPriceB: 0.005134, askPriceB: 0.005136,
  priceSpread: 0.000022, priceSpreadPercent: 0.4294,
  fundingRateA: -0.01726559, fundingRateB: -0.025,
  aprA: -3781.16421, aprB: -2737.5, aprSpread: 1043.66421,
  fundingIntervalHoursA: 4, fundingIntervalHoursB: 8, paymentsA: 6, paymentsB: 3,
  shortExchange: "Bybit", longExchange: "Binance",
  exchangeAUrl: "https://binance", exchangeBUrl: "https://bybit",
  nextFundingTimeA: "2026-12-06T16:00:00Z", nextFundingTimeB: "2026-12-06T20:00:00Z",
  lastSeenOnUtcA: "2026-12-06T15:00:00Z", lastSeenOnUtcB: "2026-12-06T15:00:05Z",
};

test("short leg becomes A with all its fields", () => {
  const oriented = orientShortFirst(row);

  assert.equal(oriented.exchangeA, "Bybit");
  assert.equal(oriented.exchangeB, "Binance");
  assert.equal(oriented.exchangeAUrl, "https://bybit");
  assert.equal(oriented.bidPriceA, 0.005134);
  assert.equal(oriented.askPriceB, 0.005112);
  assert.equal(oriented.fundingRateA, -0.025);
  assert.equal(oriented.aprB, -3781.16421);
  assert.equal(oriented.fundingIntervalHoursA, 8);
  assert.equal(oriented.paymentsB, 6);
  assert.equal(oriented.nextFundingTimeA, "2026-12-06T20:00:00Z");
  assert.equal(oriented.lastSeenOnUtcA, "2026-12-06T15:00:05Z");
  // Pair-level values do not change.
  assert.equal(oriented.aprSpread, row.aprSpread);
  assert.equal(oriented.priceSpreadPercent, row.priceSpreadPercent);
  assert.equal(oriented.shortExchange, "Bybit");
  assert.equal(row.exchangeA, "Binance", "the original row is not mutated");
});

test("rows already short-first, without direction, or futures rows keep their order", () => {
  const shortFirst = { ...row, shortExchange: "Binance", longExchange: "Bybit" };
  assert.equal(orientShortFirst(shortFirst), shortFirst);
  const noDirection = { ...row, shortExchange: null, longExchange: null };
  assert.equal(orientShortFirst(noDirection), noDirection);

  const futures = { symbol: "X", exchangeA: "OKX", exchangeB: "Bybit", bidPriceA: 1, askPriceA: 2, bidPriceB: 3, askPriceB: 4,
    exchangeAUrl: "a", exchangeBUrl: "b", shortExchange: "Bybit", longExchange: "OKX" };
  const oriented = orientShortFirst(futures);
  assert.deepEqual([oriented.exchangeA, oriented.bidPriceA, oriented.exchangeAUrl], ["Bybit", 3, "b"]);
  assert.equal("fundingRateA" in oriented, false);
});

test("daily income is APR / 365, comparable across intervals", () => {
  assert.ok(Math.abs(dailyFundingPercent(1043.66421) - 2.85935) < 1e-5);
  assert.equal(dailyFundingPercent(null), null);
});

test("rate effect: short receives positive rates, long receives negative ones", () => {
  assert.equal(fundingEffect(-0.025, "short"), -0.025);
  assert.equal(fundingEffect(-0.01726559, "long"), 0.01726559);
  assert.equal(fundingEffect(0.001, null), null);
});

test("time until the next payment", () => {
  assert.equal(formatTimeUntil(33 * 60_000), "33м");
  assert.equal(formatTimeUntil(32 * 60_000 + 1), "33м");
  assert.equal(formatTimeUntil(125 * 60_000), "2ч 5м");
  assert.equal(formatTimeUntil(4 * 3_600_000), "4ч");
  assert.equal(formatTimeUntil(0), "сейчас");
  assert.equal(formatTimeUntil(-5000), "сейчас");
});

test("APR breakdown: short receives its APR, long pays its APR", () => {
  // 1000XEC: Short Bybit −2.5% / 8h, Long Binance −1.4519% / 4h.
  const result = aprBreakdown(
    { exchange: "Bybit", rate: -0.025, payments: 3, apr: -2737.5 },
    { exchange: "Binance", rate: -0.014519, payments: 6, apr: -3179.661 },
  );
  assert.equal(result.short.receives, false);
  assert.equal(result.short.effect, -2737.5);
  assert.equal(result.long.receives, true);
  assert.ok(Math.abs(result.long.effect - 3179.661) < 1e-9);
  assert.ok(Math.abs(result.total - 442.161) < 1e-9);
  assert.ok(Math.abs(result.daily - 442.161 / 365) < 1e-9);
});

test("a leg is stale only after 30 seconds without updates", () => {
  const now = Date.parse("2026-12-06T15:01:00Z");
  assert.equal(staleAge("2026-12-06T15:00:45Z", now), null);
  assert.equal(staleAge("2026-12-06T15:00:30Z", now), null);
  assert.equal(staleAge("2026-12-06T15:00:29Z", now), 31_000);
  assert.equal(staleAge(undefined, now), null);
  assert.equal(staleAge("garbage", now), null);
});

test("data age is shown in seconds, minutes or hours", () => {
  assert.equal(formatAge(45_400), "45 с");
  assert.equal(formatAge(185_000), "3 мин");
  assert.equal(formatAge(2 * 3_600_000 + 1), "2 ч");
});

test("more pairs label uses Russian plural forms", () => {
  assert.deepEqual([1, 2, 4, 5, 11, 12, 21, 22, 25].map(morePairsLabel),
    ["+1 пара", "+2 пары", "+4 пары", "+5 пар", "+11 пар", "+12 пар", "+21 пара", "+22 пары", "+25 пар"]);
});

test("zone label shows the browser offset", () => {
  const at = (offsetMinutes) => ({ getTimezoneOffset: () => offsetMinutes });
  assert.equal(zoneLabel(at(-180)), "UTC+3");
  assert.equal(zoneLabel(at(300)), "UTC−5");
  assert.equal(zoneLabel(at(-330)), "UTC+5:30");
  assert.equal(zoneLabel(at(0)), "UTC");
});

test("selected pair matches symbol and direction, not just the exchanges", () => {
  const selected = { symbol: "xec", short: "Bybit", long: "Binance" };
  assert.equal(isSelectedPair(row, selected), true);
  assert.equal(isSelectedPair({ ...row, shortExchange: "Binance", longExchange: "Bybit" }, selected), false);
  assert.equal(isSelectedPair({ ...row, symbol: "SHIB-USDT" }, selected), false);
  assert.equal(isSelectedPair(row, null), false);
});

const signalRow = {
  priceSpreadPercent: 0.1, aprSpread: 200, fundingRateA: 0.001, fundingRateB: -0.0005,
  fundingIntervalHoursA: 8, fundingIntervalHoursB: 8, spreadApr3d: 150, positiveStreakDays: 7, historyDays: 7,
};
const keys = (row) => pairSignals(row).map(({ text, tone }) => `${text}:${tone}`);

test("delisting of a leg: red DEL after the fixed signs, with the exchange, role and settlement time", () => {
  const delisted = { ...signalRow, exchangeA: "Bybit", exchangeB: "Binance", shortExchange: "Bybit",
    delistingOnUtcB: "2026-12-17T09:00:00Z", historyDays: 1.5 };
  assert.deepEqual(keys(delisted), ["=:good", "▲:good", "7д+:good", "DEL:bad", "⇄:good", "NEW:bad"]);
  const sign = delistingSignal(delisted, "UTC");
  assert.match(sign.title, /^Long Binance: делистинг контракта, расчёт 17\.12, 09:00\n/);
  assert.equal(delistingSignal({ ...delisted, delistingOnUtcB: null }), null);
});

test("delisting sign works on futures rows and follows the leg when the row is oriented short first", () => {
  const futures = { exchangeA: "Binance", exchangeB: "Bybit", shortExchange: "Bybit",
    delistingOnUtcA: null, delistingOnUtcB: "2026-12-19T09:00:00Z" };
  const oriented = orientShortFirst(futures);
  assert.equal(oriented.delistingOnUtcA, "2026-12-19T09:00:00Z");
  assert.match(delistingSignal(oriented, "UTC").title, /^Short Bybit: делистинг контракта, расчёт 19\.12, 09:00/);
});

test("a calm pair shows only green signs", () => {
  assert.deepEqual(keys(signalRow), ["=:good", "▲:good", "7д+:good", "⇄:good"]);
});

test("risky pair: signs keep their fixed order, with payback, spike and new listing", () => {
  const risky = { ...signalRow, priceSpreadPercent: -1.2, aprSpread: 219, fundingRateB: 0.0001,
    fundingIntervalHoursB: 4, spreadApr3d: -30, positiveStreakDays: 0, historyDays: 1.5 };
  // 219% APR = 0.6% a day, so −1.2% takes 2 days of funding.
  assert.deepEqual(keys(risky), ["≠:bad", "▼:bad", "0д:bad", "◷2д:bad", "ϟ:bad", "NEW:bad"]);
});

test("order does not depend on colour: a red sign stays in its place", () => {
  assert.deepEqual(keys({ ...signalRow, priceSpreadPercent: -0.1 }), ["=:good", "▼:bad", "7д+:good", "⇄:good"]);
});

test("streak tones and missing data", () => {
  assert.deepEqual(keys({ ...signalRow, positiveStreakDays: 1.5 }).filter((k) => k.endsWith("warn")), ["1д:warn"]);
  assert.deepEqual(keys({ ...signalRow, positiveStreakDays: 3.2 }).filter((k) => k.startsWith("3д")), ["3д:good"]);
  // Under a day: hours, still red.
  assert.deepEqual(keys({ ...signalRow, positiveStreakDays: 0.76 }).filter((k) => k.endsWith("bad")), ["18ч:bad"]);
  assert.deepEqual(keys({ ...signalRow, positiveStreakDays: 0.02 }).filter((k) => k.endsWith("bad")), ["<1ч:bad"]);
  // No price spread, history or limits: only the interval sign.
  const bare = { priceSpreadPercent: 0, aprSpread: 0, fundingRateA: -0.001, fundingRateB: 0.001,
    fundingIntervalHoursA: 8, fundingIntervalHoursB: 8 };
  assert.deepEqual(keys(bare), ["=:good"]);
});

test("small adverse price spread is not a payback warning; spike needs both ratio and size", () => {
  assert.deepEqual(keys({ ...signalRow, priceSpreadPercent: -0.2 }).filter((k) => k.startsWith("◷")), []);
  assert.deepEqual(keys({ ...signalRow, aprSpread: 120, spreadApr3d: 30 }).filter((k) => k.startsWith("ϟ")), []);
  assert.deepEqual(keys({ ...signalRow, aprSpread: 400, spreadApr3d: 100 }).filter((k) => k.startsWith("ϟ")), ["ϟ:bad"]);
});

test("USD amounts are compact, with a comma", () => {
  assert.deepEqual([850, 12_300, 999_999, 1_000_000, 12_345_678, 250_000_000, 1_234_000_000, null].map(formatUsdCompact),
    ["$850", "$12,3K", "$1M", "$1M", "$12,3M", "$250M", "$1,2B", "—"]);
});

test("liquidity caption: volume and open interest; orange below $1M, red below $100K", () => {
  assert.deepEqual(liquidityCaption(12_300_000, 4_500_000), { volume: "об. $12,3M", openInterest: "OI $4,5M", tone: null });
  assert.deepEqual(liquidityCaption(400_000, null), { volume: "об. $400K", openInterest: null, tone: "warn" });
  assert.deepEqual(liquidityCaption(100_000, null).tone, "warn");
  assert.deepEqual(liquidityCaption(99_999, 50_000), { volume: "об. $100K", openInterest: "OI $50K", tone: "bad" });
  assert.deepEqual(liquidityCaption(null, 2_000_000), { volume: "об. —", openInterest: "OI $2M", tone: null });
  assert.equal(liquidityCaption(null, undefined), null);
});

test("rate limits read as ±cap or floor…cap", () => {
  assert.equal(formatRateLimit(0.02, -0.02), "±2%");
  assert.equal(formatRateLimit(0.00333, -0.00333), "±0,333%");
  assert.equal(formatRateLimit(0.02, -0.015), "−1,5%…+2%");
  assert.equal(formatRateLimit(null, undefined), null);
});

test("a rate is at the limit from 95% of it, on its own side", () => {
  assert.equal(atRateLimit(0.019, 0.02, -0.02), true);
  assert.equal(atRateLimit(0.0189, 0.02, -0.02), false);
  assert.equal(atRateLimit(-0.0143, 0.02, -0.015), true);
  assert.equal(atRateLimit(0.019, null, -0.02), false);
  assert.equal(atRateLimit(0, 0.02, -0.02), false);
});

test("MAX sign: green when the receiving leg is at the limit, red when a paying leg is", () => {
  const limits = { shortExchange: "Bybit", longExchange: "Binance", fundingRateCapA: 0.02, fundingRateFloorA: -0.02, fundingRateCapB: 0.01, fundingRateFloorB: -0.01 };
  const receiving = pairSignals({ ...signalRow, ...limits, fundingRateA: 0.02, fundingRateB: 0 });
  assert.deepEqual(receiving.filter((s) => s.key === "limit").map((s) => s.tone), ["good"]);
  assert.match(receiving.find((s) => s.key === "limit").title, /Short Bybit: ставка \+2,0000% у лимита биржи ±2% — нога получает максимум/);
  // Long pays a positive rate at its cap.
  const paying = pairSignals({ ...signalRow, ...limits, fundingRateA: 0.015, fundingRateB: 0.0099 });
  assert.deepEqual(paying.filter((s) => s.key === "limit").map((s) => s.tone), ["bad"]);
  assert.match(paying.find((s) => s.key === "limit").title, /^Long Binance: .* — нога платит максимум/);
  assert.deepEqual(keys({ ...signalRow, ...limits }).filter((k) => k.startsWith("MAX")), []);
  // Both legs at the same-side limit: the spread is pinned, a yellow warning.
  const pinned = pairSignals({ ...signalRow, ...limits, fundingRateCapB: 0.02, fundingRateFloorB: -0.02, fundingRateA: -0.02, fundingRateB: -0.02 });
  assert.deepEqual(pinned.filter((s) => s.key === "limit").map((s) => s.tone), ["warn"]);
  assert.match(pinned.find((s) => s.key === "limit").title, /зажат лимитами/);
  // The sign sits between the spike and "both legs receive".
  assert.deepEqual(keys({ ...signalRow, ...limits, fundingRateA: 0.02, fundingRateB: -0.01 }), ["=:good", "▲:good", "7д+:good", "MAX:good", "⇄:good"]);
});

test("short-first orientation swaps liquidity, limits and a held rate with the leg", () => {
  const withLimits = { ...row, fundingRateCapA: 0.02, fundingRateCapB: 0.03, volume24hUsdA: 1, volume24hUsdB: 2, fundingRateHeldA: false, fundingRateHeldB: true };
  const oriented = orientShortFirst(withLimits);
  assert.equal(oriented.fundingRateCapA, 0.03);
  assert.equal(oriented.volume24hUsdA, 2);
  assert.deepEqual([oriented.fundingRateHeldA, oriented.fundingRateHeldB], [true, false]);
});

test("short-first swaps each leg's exchange symbol and multiplier", () => {
  const pepe = { ...row, symbol: "PEPE-USDT", symbolA: "1000PEPE-USDT", symbolB: "PEPE-USDT", multiplierA: 1000, multiplierB: 1 };
  const oriented = orientShortFirst(pepe);

  assert.equal(oriented.symbol, "PEPE-USDT");
  assert.deepEqual([oriented.symbolA, oriented.multiplierA], ["PEPE-USDT", 1]);
  assert.deepEqual([oriented.symbolB, oriented.multiplierB], ["1000PEPE-USDT", 1000]);
});

test("leg mark shows the multiplier or the exchange's own ticker", () => {
  assert.equal(legMark("OKX", "PEPE-USDT", 1, "PEPE-USDT"), null);
  assert.deepEqual(legMark("Binance", "1000PEPE-USDT", 1000, "PEPE-USDT"), {
    label: "×1000",
    title: `На Binance торгуется как 1000PEPE: цена за ${(1000).toLocaleString("ru")} PEPE. Спред цены считается за одну монету`,
  });
  assert.equal(legMark("Binance", "1MBABYDOGE-USDT", 1_000_000, "BABYDOGE-USDT").label, "×1M");
  assert.equal(legMark("Bybit", "10000SATS-USDT", 10_000, "SATS-USDT").label, "×10000");
  // A suffix multiplier names the coin from the pair, not from the ticker.
  assert.match(legMark("Bybit", "SHIB1000-USDT", 1000, "SHIB-USDT").title, /как SHIB1000: цена за .* SHIB\./);
  assert.deepEqual(legMark("Bybit", "PUMPFUN-USDT", 1, "PUMP-USDT"), { label: "PUMPFUN", title: "На Bybit торгуется как PUMPFUN" });
});

test("price samples keep each leg under its own symbol and the coin price for the spread", () => {
  const samples = priceSamples({
    symbol: "PEPE-USDT", symbolA: "1000PEPE-USDT", symbolB: "PEPE-USDT", multiplierA: 1000, multiplierB: 1,
    bidPriceA: 0.01, askPriceA: 0.012, bidPriceB: 0.00001, askPriceB: 0.000011,
  });

  // OKX lists one coin, so its symbol is the coin's and both its samples are prices of one coin.
  assert.deepEqual(samples.map(({ symbol, value }) => `${symbol} ${value}`), [
    "1000PEPE-USDT 0.01", "PEPE-USDT 0.00001", "1000PEPE-USDT 0.012", "PEPE-USDT 0.000012",
    "PEPE-USDT 0.00001", "PEPE-USDT 0.00001", "PEPE-USDT 0.000011", "PEPE-USDT 0.000011",
  ]);
});

test("payback sign: tenths under ten days, whole days above, none without funding income", () => {
  const payback = (priceSpreadPercent, aprSpread) =>
    keys({ ...signalRow, priceSpreadPercent, aprSpread }).filter((key) => key.startsWith("◷"));
  // 365% APR is 1% a day.
  assert.deepEqual(payback(-1.2, 365), ["◷1,2д:bad"]);
  assert.deepEqual(payback(-12.4, 365), ["◷12д:bad"]);
  assert.deepEqual(payback(-1, 365), []);
  assert.deepEqual(payback(-1.2, 0), []);
  assert.deepEqual(payback(-1.2, -365), []);
});

test("tooltips say how long the streak and the history are", () => {
  const title = (key, values) => pairSignals({ ...signalRow, ...values }).find((sign) => sign.key === key)?.title;
  assert.match(title("streak", { positiveStreakDays: 5 / 24 }), / 5 ч подряд$/);
  assert.match(title("streak", { positiveStreakDays: 34 / 24 }), / 1 д 10 ч подряд$/);
  assert.match(title("streak", { positiveStreakDays: 2 }), / 2 д подряд$/);
  assert.match(title("streak", { positiveStreakDays: 7 }), / 7\+ д подряд$/);
  assert.match(title("streak", { positiveStreakDays: 0 }), /не в плюсе/);
  assert.match(title("new", { historyDays: 2.5 }), /всего 2 д 12 ч:/);
  assert.equal(title("new", { historyDays: 3 }), undefined);
});

test("tooltips show the signed price spread and the rates pinned at the limits", () => {
  const title = (key, values) => pairSignals({ ...signalRow, ...values }).find((sign) => sign.key === key).title;
  assert.match(title("price", { priceSpreadPercent: 0.1234 }), /^Спред цены \+0,123%/);
  assert.match(title("price", { priceSpreadPercent: -0.1234 }), /^Спред цены -0,123%/);
  assert.match(title("limit", { fundingRateA: -0.02, fundingRateB: -0.01, fundingRateCapA: 0.02, fundingRateFloorA: -0.02, fundingRateCapB: 0.01, fundingRateFloorB: -0.01 }),
    /Short -2,0000%, лимит ±2%; Long -1,0000%, лимит ±1%/);
});
