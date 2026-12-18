import { isFundingRow, type ArbitrageRow } from "../arbitrageRowModel";
import { delistingSignal, pairSignals, PRIMARY_SIGNALS, type PairSignal, type SignalTone } from "../arbitrageTableModel";

const SIGNAL_COLORS: Record<SignalTone, string> = {
  good: "var(--tg-positive)",
  warn: "var(--tg-warning)",
  bad: "var(--tg-negative)",
};

/** Width of each primary slot: "≠", "▲", "7д+"/"18ч". */
const PRIMARY_SLOT_WIDTHS: Record<string, string> = { intervals: "1em", price: "1em", streak: "2.4em" };

function SignalMark({ signal }: { signal: PairSignal }) {
  return (
    <span className="cursor-help whitespace-nowrap" style={{ color: SIGNAL_COLORS[signal.tone] }}
      title={signal.title} aria-label={signal.title}>
      {signal.text}
    </span>
  );
}

/**
 * Road-sign hints under the symbol: red ones make the pair harder to trade, green ones easier.
 * Interval, price and streak signs sit in fixed slots on the first line (an empty slot keeps its
 * place), the rarer ones follow on the second line in a fixed order. Futures rows have only the
 * delisting sign.
 */
export function PairSignals({ row }: { row: ArbitrageRow }) {
  if (!isFundingRow(row)) {
    const delisting = delistingSignal(row);
    return delisting && (
      <p className="mt-1 panel-caption font-semibold leading-tight"><SignalMark signal={delisting} /></p>
    );
  }
  const signals = pairSignals(row);
  if (signals.length === 0) return null;
  const byKey = new Map(signals.map((signal) => [signal.key, signal]));
  const extra = signals.filter((signal) => !PRIMARY_SIGNALS.includes(signal.key));
  return (
    <div className="mt-1 panel-caption font-semibold leading-tight">
      <p className="flex justify-center gap-x-1">
        {PRIMARY_SIGNALS.map((key) => {
          const signal = byKey.get(key);
          return (
            <span key={key} className="inline-block text-center" style={{ width: PRIMARY_SLOT_WIDTHS[key] }}>
              {signal && <SignalMark signal={signal} />}
            </span>
          );
        })}
      </p>
      {extra.length > 0 && (
        <p className="mt-0.5 flex flex-wrap justify-center gap-x-1.5">
          {extra.map((signal) => <SignalMark key={signal.key} signal={signal} />)}
        </p>
      )}
    </div>
  );
}
