import { formatNumber, formatPercent } from "../../shared/lib/format";
import { getHistorySeriesPresentation, orderHistoryExchanges, type HistoryDirection } from "./historySeriesPresentation";
import { PERIODS, type ExchangeType } from "../../types";
import type { HistoryAprStat } from "./aprStats";
import { TIME_RANGES, type TimeRangeType } from "../../types/history";

interface Props {
  direction: HistoryDirection;
  exchanges: ExchangeType[];
  data: HistoryAprStat[];
  isLoading: boolean;
  error?: string | null;
  selectedPeriod: TimeRangeType;
  onPeriodChange: (period: TimeRangeType) => void;
}

function partialNote(stat: HistoryAprStat | undefined) {
  return stat?.partial
    ? `История есть только за ${formatNumber(Math.round(stat.coveredDays * 10) / 10)} дн. из ${stat.days} — APR занижен`
    : undefined;
}

const columnHighlight = "color-mix(in srgb, var(--tg-button) 9%, transparent)";

export function HistoryAprSummary({ direction, exchanges, data, isLoading, error, selectedPeriod, onPeriodChange }: Props) {
  const columns = { gridTemplateColumns: `max-content repeat(${PERIODS.length}, minmax(0, 1fr))` };
  const selectedDays = TIME_RANGES.find((range) => range.value === selectedPeriod)?.days;
  return (
    <section aria-label="APR по биржам" className="mt-1 border-t border-[var(--tg-border)] pt-1 pl-[50px] pr-[20px] text-xs tabular-nums md:grid md:gap-x-2" style={columns}>
      <div className="hidden text-[var(--tg-text-secondary)] md:col-span-full md:grid md:grid-cols-subgrid">
        <span>Биржа</span>
        {PERIODS.map(({ label, days }) => {
          const range = TIME_RANGES.find((range) => range.days === days);
          if (!range) return <span key={label} className="px-1 text-right">APR · {label}</span>;
          const selected = days === selectedDays;
          return (
            <button
              key={label}
              type="button"
              aria-pressed={selected}
              onClick={() => onPeriodChange(range.value)}
              className="cursor-pointer rounded-t px-1 text-right transition-colors duration-150 hover:bg-[color-mix(in_srgb,var(--tg-button)_5%,transparent)]"
              style={selected ? { backgroundColor: columnHighlight, color: "var(--tg-button)" } : undefined}
            >
              APR · {label}
            </button>
          );
        })}
      </div>
      {orderHistoryExchanges(exchanges, direction).map((exchange, index) => {
        const { label, color } = getHistorySeriesPresentation(exchange, direction);
        const lastRow = !direction && index === exchanges.length - 1;
        return (
          <div key={exchange} className="flex flex-wrap items-baseline gap-x-2 gap-y-1 py-1 md:col-span-full md:grid md:grid-cols-subgrid md:items-stretch md:py-0">
            <span className="inline-flex items-center gap-2 whitespace-nowrap md:py-1">
              <span aria-hidden="true" className="h-0.5 w-4 shrink-0 rounded" style={{ backgroundColor: color }} />
              {label}
            </span>
            <span aria-hidden="true" className="basis-full md:hidden" />
            {PERIODS.map(({ label, days }) => {
              const stat = data.find(item => item.exchange === exchange && item.period === label);
              return (
                <span key={label}
                  className={`whitespace-nowrap px-1 text-right transition-colors duration-150 md:py-1 ${stat ? "cursor-help" : ""} ${lastRow ? "rounded-b" : ""}`}
                  style={{
                    backgroundColor: days === selectedDays ? columnHighlight : undefined,
                    color: stat?.partial ? "var(--tg-text-tertiary)" : undefined,
                  }}
                  title={stat && [
                  `${exchange} · ${label}`,
                  partialNote(stat),
                  `Сумма ставок: ${formatPercent(stat.totalFundingRatePercent, { minimumFractionDigits: 3, maximumFractionDigits: 3 })}`,
                  `Количество выплат: ${stat.paymentsCount}`,
                  `Средняя ставка за выплату: ${formatPercent(stat.avgFundingRatePercent, { minimumFractionDigits: 3, maximumFractionDigits: 3 })}`,
                ].filter(Boolean).join("\n")}>
                  <span className="text-[var(--tg-text-secondary)] md:hidden">APR · {label} </span>
                  {stat ? formatPercent(stat.apr) : "—"}
                  {stat?.partial && <sup aria-hidden="true">*</sup>}
                </span>
              );
            })}
          </div>
        );
      })}
      {direction && (
        <div className="flex flex-wrap items-baseline gap-2 border-t border-white/10 py-1 md:col-span-full md:grid md:grid-cols-subgrid md:items-stretch md:py-0">
          <span className="inline-flex basis-full items-baseline gap-1 whitespace-nowrap md:py-1">
            Спред APR
            <span className="cursor-help text-xs text-[var(--tg-text-secondary)]" title="Разница APR: Short − Long. Положительное значение — арбитраж в плюс">ⓘ</span>
          </span>
          {PERIODS.map(({ label, days }) => {
            const short = data.find(item => item.period === label && item.exchange === direction.short);
            const long = data.find(item => item.period === label && item.exchange === direction.long);
            const delta = short && long ? short.apr - long.apr : null;
            const note = [short, long].filter((stat) => stat?.partial).map((stat) => `${stat!.exchange}: ${partialNote(stat)}`).join("; ") || undefined;
            const color = delta === null || delta === 0 ? "var(--tg-text-tertiary)"
              : delta > 0 ? "var(--tg-positive)" : "var(--tg-negative)";
            return (
              <span key={label} className={`rounded-b whitespace-nowrap px-1 text-right font-semibold transition-colors duration-150 md:py-1 ${note ? "cursor-help" : ""}`}
                title={note && `Неполные данные: ${note}`}
                style={{ color, backgroundColor: days === selectedDays ? columnHighlight : undefined }}>
                <span className="md:hidden">{label} </span>
                {delta === null ? "—" : `${delta > 0 ? "+" : ""}${formatPercent(delta)}`}
                {note && <sup aria-hidden="true">*</sup>}
              </span>
            );
          })}
        </div>
      )}
      {isLoading && <p role="status" className="md:col-span-full">Загрузка APR…</p>}
      {error && <p role="status" className="md:col-span-full">{error}</p>}
    </section>
  );
}
