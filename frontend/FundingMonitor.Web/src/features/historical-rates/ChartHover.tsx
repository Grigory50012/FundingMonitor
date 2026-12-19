import React from "react";
import { DefaultZIndexes, usePlotArea, ZIndexLayer } from "recharts";
import { formatApr, formatHoverPercent, formatSigned, signColor } from "./historyChartFormat";
import { paymentNote } from "./historyChartModel";

export type PlotSize = { width: number; height: number };

export type TooltipRow = {
  key: string;
  label: string;
  color: string;
  rate?: number;
  apr?: number | null;
  interval?: number | null;
  /** The payment bridged two schedules; `interval` is how long it accrued. */
  transition?: { fromHours: number; toHours: number } | null;
  /** Time of the shown payment when it is before the cursor: "19:00". */
  paidAt?: string | false | null;
  /** Live rows: the next payment. */
  note?: string | false | null;
  /** Replaces the rate / APR / note cells. */
  cells?: [React.ReactNode, React.ReactNode, React.ReactNode];
};

export type HoverView = {
  markers: React.ReactNode;
  title: string;
  subtitle?: string | false;
  rows: TooltipRow[];
  footer: { label: string; value: number | null; text?: string };
  /** Put the tooltip at the bottom, away from the hovered values. */
  bottom: boolean;
  /** Lines under the footer: special rates at this moment, left out of the values above. */
  notes?: { key: string; label: string; color: string; text: string }[];
};

/** Cursor tracking, snapping, the vertical cursor line and tooltip placement shared by every view. */
export function ChartHover({ from, to, snap, render }: {
  from: number;
  to: number;
  snap: (ts: number) => number | undefined;
  render: (ts: number, plot: PlotSize) => HoverView;
}) {
  const plot = usePlotArea();
  const [cursor, setCursor] = React.useState<{ x: number; y: number } | null>(null);
  const tooltipRef = React.useRef<HTMLDivElement>(null);
  const inside = plot && cursor && cursor.x >= 0 && cursor.x <= plot.width && cursor.y >= 0 && cursor.y <= plot.height;
  const ts = plot && cursor && inside && plot.width > 0
    ? snap(from + cursor.x / plot.width * (to - from))
    : undefined;
  const cursorX = plot && ts != null ? (ts - from) / (to - from) * plot.width : 0;

  React.useLayoutEffect(() => {
    const tooltip = tooltipRef.current;
    if (!plot || !tooltip) return;
    const width = tooltip.offsetWidth;
    const left = cursorX + width + 12 <= plot.width ? cursorX + 12 : cursorX - width - 12;
    tooltip.style.left = `${Math.max(0, Math.min(left, plot.width - width))}px`;
  });

  if (!plot || plot.width <= 0 || plot.height <= 0) return null;
  const view = ts != null ? render(ts, plot) : null;

  return (
    <ZIndexLayer zIndex={DefaultZIndexes.activeDot}>
    <g transform={`translate(${plot.x}, ${plot.y})`}>
      <rect width={plot.width} height={plot.height} fill="transparent"
        onPointerMove={(event) => {
          const bounds = event.currentTarget.getBoundingClientRect();
          setCursor({
            x: (event.clientX - bounds.left) / bounds.width * plot.width,
            y: (event.clientY - bounds.top) / bounds.height * plot.height,
          });
        }}
        onPointerLeave={() => setCursor(null)}
        onPointerCancel={() => setCursor(null)}
      />
      {view && (
        <g pointerEvents="none">
          <line x1={cursorX} x2={cursorX} y1={0} y2={plot.height} stroke="rgba(255,255,255,0.3)" strokeWidth={1} />
          {view.markers}
          <foreignObject width={plot.width} height={plot.height} style={{ pointerEvents: "none" }}>
            <HoverTooltip view={view} tooltipRef={tooltipRef} />
          </foreignObject>
        </g>
      )}
    </g>
    </ZIndexLayer>
  );
}

function HoverTooltip({ view, tooltipRef }: { view: HoverView; tooltipRef: React.Ref<HTMLDivElement> }) {
  return (
    <div ref={tooltipRef}
      className={`absolute ${view.bottom ? "bottom-2" : "top-2"} max-w-full overflow-hidden rounded-md border border-white/12 p-2 text-xs tabular-nums`}
      style={{ maxHeight: "calc(100% - 8px)", backgroundColor: "#262626", color: "var(--tg-text)", boxShadow: "0 4px 12px rgb(0 0 0 / 40%)" }}>
      <div className="mb-1">
        {view.title}
        {view.subtitle && <span className="ml-2 text-[11px] text-[var(--tg-text-secondary)]">{view.subtitle}</span>}
      </div>
      <div className="grid grid-cols-[auto_auto_auto_auto] items-baseline gap-x-2 gap-y-1">
        {view.rows.map(({ key, label, color, rate, apr, interval, transition, paidAt, note, cells }) => (
          <React.Fragment key={key}>
            <span className="whitespace-nowrap" style={{ color }}>{label}</span>
            {cells ? (
              <>
                <span className="text-right">{cells[0]}</span>
                <span className="whitespace-nowrap text-right">{cells[1]}</span>
                <span className="whitespace-nowrap text-right text-[11px] text-[var(--tg-text-secondary)]">{cells[2]}</span>
              </>
            ) : rate != null ? (
              <>
                <span className="text-right">{formatHoverPercent(rate, 4)}</span>
                <span className="whitespace-nowrap text-right">{apr == null ? "—" : formatApr(apr)}</span>
                <span className="whitespace-nowrap text-right text-[11px] text-[var(--tg-text-secondary)]">
                  {[note, paymentNote({ paidAt, interval, transition })].filter(Boolean).join(" · ")}
                </span>
              </>
            ) : <span className="col-span-3 text-right text-[var(--tg-text-secondary)]">нет данных</span>}
          </React.Fragment>
        ))}
      </div>
      <div className="mt-1 flex justify-between gap-2 border-t border-white/10 pt-1 font-semibold">
        <span>{view.footer.label}</span>
        <span style={{ color: signColor(view.footer.value) }}>
          {view.footer.text ?? (view.footer.value == null ? "—" : formatSigned(view.footer.value))}
        </span>
      </div>
      {view.notes?.map(({ key, label, color, text }) => (
        <div key={key} className="mt-1 whitespace-nowrap text-[11px] text-[var(--tg-text-secondary)]">
          <span style={{ color }}>{label}</span> · {text}
        </div>
      ))}
    </div>
  );
}
