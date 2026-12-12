import { usePlotArea } from "recharts";

/**
 * Stroke and fill gradients `<id>-stroke` / `<id>-fill` switching from green to red at zero,
 * in plot coordinates, so they work for flat lines too.
 */
export function ZeroSplitGradients({ id, domain }: { id: string; domain: [number, number] }) {
  const plot = usePlotArea();
  if (!plot) return null;
  const zero = Math.min(1, Math.max(0, domain[1] / (domain[1] - domain[0])));
  const gradient = (suffix: string, opacityTop: number, opacityBottom: number) => (
    <linearGradient id={`${id}-${suffix}`} gradientUnits="userSpaceOnUse" x1={0} x2={0} y1={plot.y} y2={plot.y + plot.height}>
      <stop offset={0} style={{ stopColor: "var(--tg-positive)", stopOpacity: opacityTop }} />
      <stop offset={zero} style={{ stopColor: "var(--tg-positive)", stopOpacity: opacityBottom }} />
      <stop offset={zero} style={{ stopColor: "var(--tg-negative)", stopOpacity: opacityBottom }} />
      <stop offset={1} style={{ stopColor: "var(--tg-negative)", stopOpacity: opacityTop }} />
    </linearGradient>
  );
  return (
    <defs>
      {gradient("stroke", 1, 1)}
      {gradient("fill", 0.12, 0.02)}
    </defs>
  );
}
