import { formatPercent } from "../../shared/lib/format";
import { getHistorySeriesPresentation, type HistoryDirection } from "./historySeriesPresentation";
import { PERIODS, type AprPeriodStatsDto, type ExchangeType } from "../../types";

interface Props {
  direction: HistoryDirection;
  exchanges: ExchangeType[];
  data: AprPeriodStatsDto[];
  isLoading: boolean;
  error: string | null;
}

export function HistoryAprSummary({ direction, exchanges, data, isLoading, error }: Props) {
  const columns = { gridTemplateColumns: `9rem repeat(${PERIODS.length}, minmax(0, 1fr))` };
  return (
    <section aria-label="APR по биржам" className="mt-1 border-t border-[var(--tg-border)] pt-1 pl-[50px] pr-[20px] text-xs tabular-nums">
      <div className="hidden gap-2 text-[var(--tg-text-secondary)] md:grid" style={columns}>
        <span>Биржа</span>
        {PERIODS.map(({ label }) => <span key={label}>APR · {label}</span>)}
      </div>
      {exchanges.map(exchange => {
        const { label, color } = getHistorySeriesPresentation(exchange, direction);
        return (
          <div key={exchange} className="flex flex-wrap items-baseline gap-x-2 gap-y-1 py-1 md:grid" style={columns}>
            <span className="inline-flex items-center gap-2">
              <span aria-hidden="true" className="h-0.5 w-4 shrink-0 rounded" style={{ backgroundColor: color }} />
              {label}
            </span>
            <span aria-hidden="true" className="basis-full md:hidden" />
            {PERIODS.map(({ label }) => {
              const stat = data.find(item => item.exchange === exchange && item.period === label);
              return (
                <span key={label} className={stat ? "cursor-help" : undefined} title={stat && [
                  `${exchange} · ${label}`,
                  `Сумма ставок: ${formatPercent(stat.totalFundingRatePercent, { minimumFractionDigits: 3, maximumFractionDigits: 3 })}`,
                  `Количество выплат: ${stat.paymentsCount}`,
                  `Средняя ставка за выплату: ${formatPercent(stat.avgFundingRatePercent, { minimumFractionDigits: 3, maximumFractionDigits: 3 })}`,
                ].join("\n")}>
                  <span className="text-[var(--tg-text-secondary)] md:hidden">APR · {label} </span>
                  {stat ? formatPercent(stat.apr) : "—"}
                </span>
              );
            })}
          </div>
        );
      })}
      {direction && (
        <div className="flex flex-wrap items-baseline gap-2 border-t border-[var(--tg-border)] py-1 md:grid" style={columns}>
          <span className="basis-full" title={`Short: ${direction.short}, Long: ${direction.long}`}>Разница APR (Short − Long)</span>
          {PERIODS.map(({ label }) => {
            const short = data.find(item => item.period === label && item.exchange === direction.short);
            const long = data.find(item => item.period === label && item.exchange === direction.long);
            const delta = short && long ? short.apr - long.apr : null;
            const color = delta === null || delta === 0 ? "var(--tg-text-tertiary)"
              : delta > 0 ? "var(--tg-positive)" : "var(--tg-negative)";
            return (
              <span key={label} className="whitespace-nowrap" style={{ color }}>
                <span className="md:hidden">{label} </span>
                {delta === null ? "—" : `${delta > 0 ? "+" : ""}${formatPercent(delta)}`}
              </span>
            );
          })}
        </div>
      )}
      {isLoading && <p role="status">Загрузка APR…</p>}
      {error && <p role="status">{error}</p>}
    </section>
  );
}
