import { ExchangeLink } from "../../entities/exchange/ExchangeLink";
import { formatNumber } from "../../shared/lib/format";
import { formatIntervalChanges } from "./pairAnalysisFormat";
import type { HistoryLeg } from "./pairAnalysisModel";

/**
 * Short and Long legs with links and intervals, for when the pair has no live row to show them.
 * Different intervals are orange; "(менялся)" lists the changes in its tooltip.
 */
export function HistoryLegs({ legs }: { legs: readonly HistoryLeg[] }) {
  const [short, long] = legs;
  const differentIntervals = short?.intervalHours != null && long?.intervalHours != null &&
    short.intervalHours !== long.intervalHours;
  return (
    <p className="mb-2 flex flex-wrap items-center gap-x-3 gap-y-1 panel-text text-[var(--tg-text-secondary)]">
      {legs.map(({ role, exchange, url, intervalHours, intervalChanges }, index) => (
        <span key={role} className="inline-flex items-center gap-1.5 whitespace-nowrap">
          {index > 0 && <span aria-hidden="true" className="mr-1.5 text-[var(--tg-text-tertiary)]">/</span>}
          {/* Same role colours as the table; line colours are in the legend under the chart. */}
          <span className="font-semibold" style={{ color: role === "Short" ? "var(--tg-negative)" : "var(--tg-positive)" }}>{role}</span>
          <ExchangeLink exchange={exchange} url={url} />
          {intervalHours != null && (
            <> · <span
              className={differentIntervals ? "text-[var(--tg-warning)]" : undefined}
              title={differentIntervals ? "Разные интервалы выплат" : undefined}
            >{formatNumber(intervalHours)}ч</span></>
          )}
          {intervalChanges.length > 0 && (
            <span title={formatIntervalChanges(intervalChanges)}>{" "}(менялся)</span>
          )}
        </span>
      ))}
    </p>
  );
}

/** Quiet line over the chart when a leg's interval changed in the period; the live row shows the rest. */
export function IntervalNotes({ legs }: { legs: readonly HistoryLeg[] }) {
  const changed = legs.filter(({ intervalChanges }) => intervalChanges.length > 0);
  if (changed.length === 0) return null;
  return (
    <p className="mb-1 panel-caption text-[var(--tg-text-tertiary)]">
      {changed.map(({ exchange, intervalChanges }) => `Интервал ${exchange} менялся: ${formatIntervalChanges(intervalChanges)}`).join(" · ")}
    </p>
  );
}
