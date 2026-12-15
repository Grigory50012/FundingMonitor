import { formatHour } from "./historyChartFormat";
import { INTERVAL_MARK_NEUTRAL, intervalMarkLines, type IntervalMarkGroup } from "./historyChartModel";

const LINE_HEIGHT = 13;
/** Labels nearer the right edge than this are drawn left of their line. */
const FLIP_WIDTH = 72;

/**
 * Text at the top of an interval-change line: "4ч → 1ч" in the colour of the exchange's chart
 * line, or neutral when several exchanges changed alike. A change announced past the plot shows
 * its time: "с 01:00 8ч → 1ч".
 */
export function IntervalMarkLabel({ viewBox, group, colorOf, plotRight }: {
  /** Set by Recharts: the reference line's box. */
  viewBox?: { x?: number; y?: number };
  group: IntervalMarkGroup;
  colorOf: (exchange: string) => string;
  /** X of the plot's right edge. */
  plotRight: number;
}) {
  const x = viewBox?.x ?? 0;
  const y = (viewBox?.y ?? 0) + 2;
  const flip = group.atEdge || x > plotRight - FLIP_WIDTH;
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
        <tspan key={text} x={flip ? x - 4 : x + 4} y={y + index * LINE_HEIGHT}
          fill={exchanges.length > 1 ? INTERVAL_MARK_NEUTRAL : colorOf(exchanges[0])}>
          {index === 0 ? when : ""}{text}
        </tspan>
      ))}
    </text>
  );
}
