import { DefaultZIndexes, usePlotArea, ZIndexLayer } from "recharts";
import type { SpecialRatePoint } from "./historyChartData";

const OUTER_RADIUS = 9;
const INNER_RADIUS = 4;

/** Five-pointed star centred on (x, y). */
function starPath(x: number, y: number) {
  const points = Array.from({ length: 10 }, (_, index) => {
    const radius = index % 2 === 0 ? OUTER_RADIUS : INNER_RADIUS;
    const angle = -Math.PI / 2 + index * Math.PI / 5;
    return `${(x + radius * Math.cos(angle)).toFixed(2)},${(y + radius * Math.sin(angle)).toFixed(2)}`;
  });
  return `M${points.join("L")}Z`;
}

/**
 * Special rates (dividends) as stars on the line, in the line's colour, in place of the round dot of
 * the point at that minute: apart from the dashed lines of interval changes. Details are in the chart tooltip.
 */
export function SpecialRateMarkers({ points, from, to, valueDomain, colorOf }: {
  points: readonly SpecialRatePoint[];
  from: number;
  to: number;
  valueDomain: readonly [number, number];
  colorOf: (point: SpecialRatePoint) => string;
}) {
  const plot = usePlotArea();
  if (!plot || plot.width <= 0 || plot.height <= 0 || points.length === 0) return null;
  const [min, max] = valueDomain;
  return (
    <ZIndexLayer zIndex={DefaultZIndexes.line + 1}>
      <g pointerEvents="none">
        {points.map((point) => {
          const x = plot.x + (point.ts - from) / (to - from) * plot.width;
          const y = plot.y + (max - point.value) / (max - min) * plot.height;
          return (
            <path key={`${point.mark.exchange}-${point.mark.ts}`} d={starPath(x, y)}
              fill={colorOf(point)} stroke="var(--tg-bg-secondary)" strokeWidth={1.5} strokeLinejoin="round" />
          );
        })}
      </g>
    </ZIndexLayer>
  );
}
