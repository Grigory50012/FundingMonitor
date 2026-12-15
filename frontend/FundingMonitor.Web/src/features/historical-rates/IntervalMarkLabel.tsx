import { formatHour } from "./historyChartFormat";
import { INTERVAL_LABEL_LINE_HEIGHT, INTERVAL_MARK_NEUTRAL, intervalMarkLines, type IntervalLabelPlacement, type IntervalMarkGroup } from "./historyChartModel";


/**
 * Text at the top of an interval-change line: "4ч → 1ч" in the colour of the exchange's chart
 * line, or neutral when several exchanges changed alike. A change announced past the plot shows
 * its time: "с 01:00 8ч → 1ч".
 */
export function IntervalMarkLabel({ viewBox, group, colorOf, placement }: {
  /** Set by Recharts: the reference line's box. */
  viewBox?: { x?: number; y?: number };
  group: IntervalMarkGroup;
  colorOf: (exchange: string) => string;
  /** Side and row from `layoutIntervalLabels`, so neighbouring labels do not overlap. */
  placement: IntervalLabelPlacement;
}) {
  const x = viewBox?.x ?? 0;
  const y = (viewBox?.y ?? 0) + 2 + placement.row * INTERVAL_LABEL_LINE_HEIGHT;
  const { flip } = placement;
  const lines = intervalMarkLines(group);
  const when = group.atEdge ? `с ${formatHour(group.marks[0].ts)} ` : "";
  return (
    <text x={flip ? x - 4 : x + 4} y={y} textAnchor={flip ? "end" : "start"} dominantBaseline="hanging"
      fontSize={11} className="tabular-nums" style={{ paintOrder: "stroke", stroke: "var(--tg-bg-secondary)", strokeWidth: 3 }}>
      <title>
        {lines.map(({ text, exchanges }) => `Интервал ${exchanges.join(" и ")}: ${text}`).join("\n")}
        {group.atEdge && `\nс ${formatHour(group.marks[0].ts)} по данным биржи`}
      </title>
      {lines.map(({ text, exchanges }, index) => (
        <tspan key={text} x={flip ? x - 4 : x + 4} y={y + index * INTERVAL_LABEL_LINE_HEIGHT}
          fill={exchanges.length > 1 ? INTERVAL_MARK_NEUTRAL : colorOf(exchanges[0])}>
          {index === 0 ? when : ""}{text}
        </tspan>
      ))}
    </text>
  );
}
