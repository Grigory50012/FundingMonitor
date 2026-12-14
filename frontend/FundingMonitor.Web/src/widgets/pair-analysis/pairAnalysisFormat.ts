import { formatNumber } from "../../shared/lib/format";
import type { IntervalChange } from "./pairAnalysisModel";

const changeDay = new Intl.DateTimeFormat("ru", { day: "numeric", month: "short" });
const changeTime = new Intl.DateTimeFormat("ru", { hour: "2-digit", minute: "2-digit" });

/** "5 дек 08:00: 8ч → 4ч"; a change the exchange announced: "с 5 дек 08:00: 8ч → 4ч (по данным биржи)". */
function formatIntervalChange({ ts, fromMinutes, toMinutes, announced }: IntervalChange) {
  const text = `${changeDay.format(ts).replace(/\.$/, "")} ${changeTime.format(ts)}: ` +
    `${formatNumber(fromMinutes / 60)}ч → ${formatNumber(toMinutes / 60)}ч`;
  return announced ? `с ${text} (по данным биржи)` : text;
}

export function formatIntervalChanges(changes: readonly IntervalChange[]) {
  return changes.map(formatIntervalChange).join("; ");
}
