import type { ExchangeType } from "../../types";

export type AprPeriod = { label: string; days: number };

export type HistoryAprStat = {
  exchange: ExchangeType;
  period: string;
  days: number;
  apr: number;
  totalFundingRatePercent: number;
  paymentsCount: number;
  avgFundingRatePercent: number;
  /** History does not reach back to the start of the window, so the APR is understated. */
  partial: boolean;
  /** Days of history actually available inside the window. */
  coveredDays: number;
};

type FundingPayment = { exchange: ExchangeType; fundingRate: number; fundingTime: string };

const DAY_MS = 86_400_000;
const DEFAULT_GAP_MS = 8 * 3_600_000;

/**
 * APR over a rolling window: payments in (now − days, now] are summed and
 * annualized as sum × 365 / days. This matches what the chart shows for the
 * same period (the backend used calendar UTC days, which made the current
 * partial day count as a full one).
 */
export function calculateAprStats(
  rows: readonly FundingPayment[],
  periods: readonly AprPeriod[],
  now: number,
): HistoryAprStat[] {
  const byExchange = new Map<ExchangeType, { ts: number; rate: number }[]>();
  for (const row of rows) {
    const ts = Date.parse(row.fundingTime);
    if (!Number.isFinite(ts) || ts > now || !Number.isFinite(row.fundingRate)) continue;
    const payments = byExchange.get(row.exchange) ?? [];
    payments.push({ ts, rate: row.fundingRate });
    byExchange.set(row.exchange, payments);
  }

  const result: HistoryAprStat[] = [];
  for (const [exchange, payments] of byExchange) {
    payments.sort((a, b) => a.ts - b.ts);
    const oldest = payments[0].ts;
    const firstGap = payments.length > 1 ? payments[1].ts - oldest : DEFAULT_GAP_MS;

    for (const { label, days } of periods) {
      const start = now - days * DAY_MS;
      let total = 0;
      let count = 0;
      for (let index = payments.length - 1; index >= 0 && payments[index].ts > start; index--) {
        total += payments[index].rate;
        count++;
      }
      if (count === 0) continue;

      const partial = oldest - start > firstGap;
      const totalPercent = total * 100;
      result.push({
        exchange,
        period: label,
        days,
        apr: totalPercent * (365 / days),
        totalFundingRatePercent: totalPercent,
        paymentsCount: count,
        avgFundingRatePercent: totalPercent / count,
        partial,
        coveredDays: partial ? (now - oldest) / DAY_MS : days,
      });
    }
  }
  return result;
}
