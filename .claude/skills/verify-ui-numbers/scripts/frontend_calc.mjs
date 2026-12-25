// Runs the real frontend models on API data, as the dashboard does, without a browser.
// Usage: node frontend_calc.mjs <repo-root> <json-input>   (input: {row, history: {Exchange: [...]}, nowMs})
// Prints JSON: { aprStats, signals } — what the screen renders from this data.
import { readFileSync } from "node:fs";
import { pathToFileURL } from "node:url";
import { join } from "node:path";

const [repoRoot, inputPath] = process.argv.slice(2);
const web = join(repoRoot, "frontend/FundingMonitor.Web/src/features");
const { calculateAprStats } = await import(pathToFileURL(join(web, "historical-rates/aprStats.ts")).href);
const { splitSpecialRates } = await import(pathToFileURL(join(web, "historical-rates/historyChartModel.ts")).href);
const { orientShortFirst, pairSignals } = await import(pathToFileURL(join(web, "arbitrage/arbitrageTableModel.ts")).href);

const PERIODS = [
  { label: "1 день", days: 1 }, { label: "2 дня", days: 2 }, { label: "3 дня", days: 3 },
  { label: "7 дней", days: 7 }, { label: "14 дней", days: 14 }, { label: "21 день", days: 21 }, { label: "30 дней", days: 30 },
];

const { row, history, nowMs } = JSON.parse(readFileSync(inputPath, "utf8"));
// usePairHistory leaves one-off special rates out of APR.
const rows = splitSpecialRates(Object.values(history).flat()).regular;
// usePairHistory floors now to the minute before calling calculateAprStats.
const aprStats = calculateAprStats(rows, PERIODS, Math.floor(nowMs / 60_000) * 60_000);
const signals = pairSignals(orientShortFirst(row)).map(({ key, text, tone }) => ({ key, text, tone }));
console.log(JSON.stringify({ aprStats, signals }));
