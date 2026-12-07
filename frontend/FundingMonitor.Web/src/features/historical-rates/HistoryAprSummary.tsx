import { useState } from "react";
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

// Same neutral highlight as the selected segment of SegmentedControl.
const columnHighlight = "color-mix(in srgb, var(--tg-text) 7%, transparent)";
const columnHover = "color-mix(in srgb, var(--tg-text) 4%, transparent)";

export function HistoryAprSummary({ direction, exchanges, data, isLoading, error, selectedPeriod, onPeriodChange }: Props) {
  const columns = { gridTemplateColumns: `max-content repeat(${PERIODS.length}, minmax(0, 1fr))` };
  const selectedDays = TIME_RANGES.find((range) => range.value === selectedPeriod)?.days;
  // The whole column (header and values) selects the period, and hovering any
  // part of it highlights the full column so the action is discoverable.
  const [hoveredDays, setHoveredDays] = useState<number | null>(null);
  const column = (days: number) => {
    const range = TIME_RANGES.find((item) => item.days === days);
    const selected = days === selectedDays;
    const selectable = range != null && !selected;
    return {
      selected,
      selectable,
      background: selected ? columnHighlight : selectable && hoveredDays === days ? columnHover : undefined,
      handlers: range ? {
        onMouseEnter: () => setHoveredDays(days),
        onMouseLeave: () => setHoveredDays((current) => (current === days ? null : current)),
        onClick: () => onPeriodChange(range.value),
      } : {},
    };
  };
  const clickHint = (label: string) => `Нажмите, чтобы показать ${label} на графике`;
  return (
    <section aria-label="APR по биржам" className="mt-1 border-t border-[var(--tg-border)] pt-1 pl-[50px] pr-[20px] text-xs tabular-nums md:grid md:gap-x-2" style={columns}>
      <div className="hidden text-[var(--tg-text-secondary)] md:col-span-full md:grid md:grid-cols-subgrid">
        <span>Биржа</span>
        {PERIODS.map(({ label, days }) => {
          const { selected, selectable, background, handlers } = column(days);
          if (!handlers.onClick) return <span key={label} className="px-1 text-right">APR · {label}</span>;
          return (
            <button
              key={label}
              type="button"
              aria-pressed={selected}
              title={selectable ? clickHint(label) : `${label} — показано на графике`}
              {...handlers}
              className={`rounded-t px-1 text-right transition-colors duration-150 ${selectable ? "cursor-pointer hover:text-[var(--tg-text)]" : "cursor-default"}`}
              style={{ backgroundColor: background, color: selected ? "var(--tg-text)" : undefined }}
            >
              <span className={selectable ? "underline decoration-dotted decoration-from-font underline-offset-[3px]" : undefined}>
                APR · {label}
              </span>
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
              const { selectable, background, handlers } = column(days);
              return (
                <span key={label}
                  {...handlers}
                  className={`whitespace-nowrap px-1 text-right transition-colors duration-150 md:py-1 ${selectable ? "cursor-pointer" : ""} ${lastRow ? "rounded-b" : ""}`}
                  style={{
                    backgroundColor: background,
                    color: stat?.partial ? "var(--tg-text-tertiary)" : undefined,
                  }}
                  title={stat && [
                  `${exchange} · ${label}`,
                  partialNote(stat),
                  `Сумма ставок: ${formatPercent(stat.totalFundingRatePercent, { minimumFractionDigits: 3, maximumFractionDigits: 3 })}`,
                  `Количество выплат: ${stat.paymentsCount}`,
                  `Средняя ставка за выплату: ${formatPercent(stat.avgFundingRatePercent, { minimumFractionDigits: 3, maximumFractionDigits: 3 })}`,
                  selectable && "",
                  selectable && clickHint(label),
                ].filter((line) => line !== false && line !== undefined).join("\n")}>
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
            const { selectable, background, handlers } = column(days);
            const color = delta === null || delta === 0 ? "var(--tg-text-tertiary)"
              : delta > 0 ? "var(--tg-positive)" : "var(--tg-negative)";
            return (
              <span key={label} {...handlers}
                className={`rounded-b whitespace-nowrap px-1 text-right font-semibold transition-colors duration-150 md:py-1 ${selectable ? "cursor-pointer" : ""}`}
                title={[note && `Неполные данные: ${note}`, selectable && clickHint(label)].filter(Boolean).join("\n\n") || undefined}
                style={{ color, backgroundColor: background }}>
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
