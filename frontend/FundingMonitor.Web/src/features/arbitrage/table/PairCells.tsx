import { coinOf } from "../../../entities/coin/model";
import { formatPercent } from "../../../shared/lib/format";
import type { PriceFormat } from "../../../shared/lib/priceFormat";
import { PriceValue } from "../../../shared/ui/PriceValue";
import type { FundingArbitrageDto } from "../../../types";
import { isFundingRow, type ArbitrageRow } from "../arbitrageRowModel";
import { dailyFundingPercent } from "../arbitrageTableModel";
import { moneyColor, QUIET_TEXT, signedPercent } from "./tableStyles";

/** APR of the pair at current rates; coloured only for futures, where it is a cost or a bonus of holding. */
export function AprValue({ row }: { row: ArbitrageRow }) {
  const apr = row.aprSpread;
  const text = apr === null ? "—" : formatPercent(apr, { minimumFractionDigits: 0 });
  if (isFundingRow(row)) return text;
  return <span style={{ color: moneyColor(apr) }}>{text}</span>;
}

const HISTORY_WINDOWS = [
  { key: "spreadApr1d", days: 1, label: "1д", long: "1 день" },
  { key: "spreadApr3d", days: 3, label: "3д", long: "3 дня" },
  { key: "spreadApr7d", days: 7, label: "7д", long: "7 дней" },
] as const;

const wholePercent = (value: number) => formatPercent(value, { minimumFractionDigits: 0, maximumFractionDigits: 0 });

/**
 * Spread APR over past payments (1/3/7 days) and how much of the last week it was
 * positive: shows whether the current APR is a trend or a one-minute spike.
 */
export function HistoryApr({ row }: { row: FundingArbitrageDto }) {
  const values = HISTORY_WINDOWS.map((window) => {
    const value = row[window.key] ?? null;
    // History shorter than the window: the value covers fewer days and reads low.
    const partial = value != null && row.historyDays != null && row.historyDays < window.days - 0.05;
    return { ...window, value, partial };
  });
  const [day, threeDays, week] = values;
  if (values.every(({ value }) => value == null)) return <span style={QUIET_TEXT}>—</span>;

  const short = (item: (typeof values)[number]) => item.value == null ? "—"
    : `${signedPercent(item.value, 0)}${item.partial ? "*" : ""}`;
  const title = [
    "Спред APR по прошлым выплатам (Short − Long):",
    ...values.map((item) => `${item.long}: ${item.value == null ? "нет данных" : signedPercent(item.value)}${item.partial ? "*" : ""}`),
    row.positiveShare7d != null && `В плюсе ${wholePercent(row.positiveShare7d)} времени за 7 дней`,
    values.some(({ partial }) => partial) && row.historyDays != null &&
      `* История есть только за ${formatPercent(row.historyDays, { minimumFractionDigits: 0, maximumFractionDigits: 1 }).replace("%", "")} дн. — значение неполное`,
  ].filter(Boolean).join("\n");

  return (
    <div title={title}>
      <p className="panel-value" style={{ color: moneyColor(threeDays.value), opacity: threeDays.partial ? 0.6 : 1 }}>
        {threeDays.value == null ? "—" : `${signedPercent(threeDays.value, 1)}${threeDays.partial ? "*" : ""}`}
      </p>
      <p className="panel-caption whitespace-nowrap" style={QUIET_TEXT}>
        1д <span style={{ color: moneyColor(day.value) }}>{short(day)}</span>
        {" · "}7д <span style={{ color: moneyColor(week.value) }}>{short(week)}</span>
      </p>
      {row.positiveShare7d != null && (
        <p className="panel-caption whitespace-nowrap" style={QUIET_TEXT}>
          в плюсе {wholePercent(row.positiveShare7d)}
        </p>
      )}
    </div>
  );
}

export function DailyIncome({ row }: { row: FundingArbitrageDto }) {
  const daily = dailyFundingPercent(row.aprSpread);
  return daily == null ? "—" : formatPercent(daily, { minimumFractionDigits: 2, maximumFractionDigits: 3 });
}

/** Price spread of the pair in percent, and in dollars per coin under it. */
export function PriceSpread({ item, format }: { item: ArbitrageRow; format: PriceFormat }) {
  const percent = item.priceSpreadPercent;
  const sign = percent > 0 ? "+" : percent < 0 ? "-" : "";
  const color = percent > 0
    ? "var(--tg-positive)"
    : percent < 0 ? "var(--tg-negative)" : "var(--tg-text)";
  return (
    <>
      <p className="panel-value" style={{ color }}>
        {sign}{formatPercent(Math.abs(percent), { minimumFractionDigits: 4, maximumFractionDigits: 4 })}
      </p>
      <p className="panel-caption" style={QUIET_TEXT}
        title={item.multiplierA > 1 || item.multiplierB > 1
          ? `Разница цен за одну монету ${coinOf(item.symbol)}` : undefined}>
        <PriceValue value={item.priceSpread} format={format} showPlus />
      </p>
    </>
  );
}
