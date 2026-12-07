import { formatNumber, formatPercent } from "../../shared/lib/format";
import React from "react";
import {
  ComposedChart,
  Line,
  Area,
  XAxis,
  YAxis,
  CartesianGrid,
  usePlotArea,
  DefaultZIndexes,
  ZIndexLayer,
  ResponsiveContainer,
  ReferenceLine,
} from "recharts";
import { getHistorySeriesPresentation, orderHistoryExchanges, type HistoryDirection } from "./historySeriesPresentation";
import type { HistoricalFundingRateDto, ExchangeType } from "../../types";
import { TIME_RANGES, type TimeRangeType } from "../../types/history";
import { niceTicks } from "./niceTicks";
import { annualize, buildCumulativeSeries, buildSpreadSeries, paymentIntervals, type CumulativePoint, type SpreadPoint } from "./spreadSeries";

export type HistoryChartView = "spread" | "cumulative" | "exchanges";

interface HistoryPanelProps {
  /** History of the selected exchanges; may reach before the period, it is cut here. */
  data: HistoricalFundingRateDto[];
  selectedExchanges: ExchangeType[];
  direction: HistoryDirection;
  timeRange?: TimeRangeType;
  intervalHoursByExchange?: Partial<Record<ExchangeType, number>>;
  /** Live funding rates of the selected pair (rate in percent per payment). */
  currentRates?: CurrentFundingRate[];
  /** When the live rates were fetched (ms); older than 3 minutes is shown as stale. */
  currentUpdatedAt?: number;
  /** "spread" draws the APR spread Short − Long, "cumulative" the funding earned since the period start; both need a direction. */
  view?: HistoryChartView;
  /** APR spread over the selected period, as in the APR table; drawn as a dashed line. */
  averageSpread?: { value: number; label: string; partial: boolean } | null;
}

export type CurrentFundingRate = {
  exchange: ExchangeType;
  rate: number;
  intervalHours: number | null;
  nextFundingTime: number | null;
};

const STALE_CURRENT_MS = 3 * 60_000;

const hourFormatter = new Intl.DateTimeFormat("ru", { hour: "2-digit", minute: "2-digit" });
const dayFormatter = new Intl.DateTimeFormat("ru", { day: "numeric", month: "short" });
const zoneFormatter = new Intl.DateTimeFormat("en", { timeZoneName: "shortOffset" });
const tickStepHours: Record<TimeRangeType, number> = {
  "1d": 4, "2d": 8, "3d": 8, "1w": 24, "2w": 48, "3w": 96, "1m": 96,
};

type Timed = { ts: number };
type HistoryPoint = { ts: number; rate: number };
type CurrentPoint = HistoryPoint & { intervalHours: number | null; nextFundingTime: number | null };
type PlotSize = { width: number; height: number };

function findPayment(points: readonly Timed[], ts: number) {
  let lo = 0;
  let hi = points.length;
  while (lo < hi) {
    const mid = Math.floor((lo + hi) / 2);
    if (points[mid].ts <= ts) lo = mid + 1;
    else hi = mid;
  }
  return lo - 1;
}

function findNearestTime(lists: readonly (readonly Timed[])[], ts: number) {
  let nearest: number | undefined;
  let nearestDistance = Infinity;
  for (const points of lists) {
    const index = findPayment(points, ts);
    for (const point of [points[index], points[index + 1]]) {
      if (!point) continue;
      const distance = Math.abs(point.ts - ts);
      if (distance < nearestDistance || (distance === nearestDistance && nearest != null && point.ts < nearest)) {
        nearest = point.ts;
        nearestDistance = distance;
      }
    }
  }
  return nearest;
}

function formatHoverPercent(value: number, digits: number) {
  return formatPercent(value, {
    minimumFractionDigits: digits,
    maximumFractionDigits: digits,
  }).replace("-", "−");
}

function formatApr(value: number) {
  return formatHoverPercent(value, Math.abs(value) > 1000 ? 0 : 2);
}

function formatSigned(value: number) {
  return `${value > 0 ? "+" : ""}${formatApr(value)}`;
}

function formatDuration(ms: number) {
  const minutes = Math.max(0, Math.round(ms / 60_000));
  if (minutes < 60) return `${minutes}м`;
  const rest = minutes % 60;
  return rest ? `${Math.floor(minutes / 60)}ч ${rest}м` : `${minutes / 60}ч`;
}

function signColor(value: number | null | undefined) {
  return value == null || value === 0 ? "var(--tg-text-secondary)"
    : value > 0 ? "var(--tg-positive)" : "var(--tg-negative)";
}

type TooltipRow = {
  key: string;
  label: string;
  color: string;
  rate?: number;
  apr?: number | null;
  interval?: number | null;
  note?: string | false | null;
  /** Replaces the rate / APR / note cells. */
  cells?: [React.ReactNode, React.ReactNode, React.ReactNode];
};

type HoverView = {
  markers: React.ReactNode;
  title: string;
  subtitle?: string | false;
  rows: TooltipRow[];
  footer: { label: string; value: number | null; text?: string };
  /** Put the tooltip at the bottom, away from the hovered values. */
  bottom: boolean;
};

/** Cursor tracking, snapping, the vertical cursor line and tooltip placement shared by both views. */
function ChartHover({ from, to, snap, render }: {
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
            <div ref={tooltipRef}
              className={`absolute ${view.bottom ? "bottom-2" : "top-2"} max-w-full overflow-hidden rounded-md border border-white/12 p-2 text-xs tabular-nums`}
              style={{ maxHeight: "calc(100% - 8px)", backgroundColor: "#262626", color: "var(--tg-text)", boxShadow: "0 4px 12px rgb(0 0 0 / 40%)" }}>
              <div className="mb-1">
                {view.title}
                {view.subtitle && <span className="ml-2 text-[11px] text-[var(--tg-text-secondary)]">{view.subtitle}</span>}
              </div>
              <div className="grid grid-cols-[auto_auto_auto_auto] items-baseline gap-x-2 gap-y-1">
                {view.rows.map(({ key, label, color, rate, apr, interval, note, cells }) => (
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
                          {note}
                          {interval != null && interval > 0 && ` · ${formatNumber(interval)}ч`}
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
            </div>
          </foreignObject>
        </g>
      )}
    </g>
    </ZIndexLayer>
  );
}

function hoverTitle(ts: number, atNow: boolean, currentStale: boolean, currentUpdatedAt?: number) {
  return {
    title: atNow ? `Сейчас, ${hourFormatter.format(ts)}` : `${dayFormatter.format(ts).replace(/\.$/, "")}, ${hourFormatter.format(ts)}`,
    subtitle: atNow && currentStale && currentUpdatedAt != null && `данные на ${hourFormatter.format(currentUpdatedAt)}`,
  };
}

function nextPaymentNote(current: CurrentPoint, ts: number) {
  return current.nextFundingTime != null && `след. ${hourFormatter.format(current.nextFundingTime)} (${formatDuration(current.nextFundingTime - ts)})`;
}

/** Vertical gradient switching colour at zero, in plot coordinates (works for flat lines too). */
function ZeroSplitGradients({ id, domain }: { id: string; domain: [number, number] }) {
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

function getUtcTicks(from: number, to: number, stepHours: number, plotWidth: number) {
  const step = stepHours * 3_600_000;
  const ticks: number[] = [];
  for (let ts = Math.ceil(from / step) * step; ts <= to; ts += step) {
    const previous = ticks.at(-1);
    if (previous === undefined || (ts - previous) / (to - from) * plotWidth >= 40) {
      ticks.push(ts);
    }
  }
  return ticks;
}

function getTimeTicks(from: number, to: number, stepHours: number, plotWidth: number) {
  const start = new Date(from);
  const end = new Date(to);
  const firstDay = Date.UTC(start.getFullYear(), start.getMonth(), start.getDate()) / 86_400_000;
  const lastDay = Date.UTC(end.getFullYear(), end.getMonth(), end.getDate()) / 86_400_000;
  const stepDays = Math.max(1, stepHours / 24);
  const ticks: number[] = [];
  let previousX = -Infinity;

  for (let day = Math.ceil(firstDay / stepDays) * stepDays; day <= lastDay; day += stepDays) {
    const calendarDay = new Date(day * 86_400_000);
    for (let hour = 0; hour < 24; hour += stepHours) {
      const localTime = new Date(calendarDay.getUTCFullYear(), calendarDay.getUTCMonth(), calendarDay.getUTCDate(), hour);
      if (localTime.getHours() !== hour) continue;

      const ts = localTime.getTime();
      const x = (ts - from) / (to - from) * plotWidth;
      if (x >= 40 && plotWidth - x >= 40 && x - previousX >= 40) {
        ticks.push(ts);
        previousX = x;
      }
    }
  }
  return ticks;
}

export const HistoryChartPanel: React.FC<HistoryPanelProps> = ({
  data,
  selectedExchanges,
  direction,
  timeRange = "1m",
  intervalHoursByExchange,
  currentRates,
  currentUpdatedAt,
  view = "exchanges",
  averageSpread,
}) => {
  const gradientId = React.useId().replace(/:/g, "");
  const [chartWidth, setChartWidth] = React.useState(0);
  // Re-render once a minute so "now" and the live-rate segment move forward.
  const [, setMinuteTick] = React.useState(0);
  React.useEffect(() => {
    const id = window.setInterval(() => setMinuteTick((tick) => tick + 1), 60_000);
    return () => window.clearInterval(id);
  }, []);
  const to = Date.now();
  const periodDays = TIME_RANGES.find((range) => range.value === timeRange)?.days ?? 30;
  const from = to - periodDays * 24 * 60 * 60 * 1000;
  // A little room right of "now" so the live-rate point is not clipped by the plot edge.
  const domainEnd = to + (to - from) * 0.015;
  const zone = new Date(from).getTimezoneOffset() === new Date(to).getTimezoneOffset()
    ? zoneFormatter.formatToParts(to).find((part) => part.type === "timeZoneName")?.value.replace("GMT", "UTC")
    : zoneFormatter.resolvedOptions().timeZone;

  const allExchanges = orderHistoryExchanges(selectedExchanges, direction);
  // Intervals (and the spread) are computed on the whole history, so the first
  // payment of the period gets its interval from the payment before it.
  const fullSeries = allExchanges.map((exchange) =>
    data
      .filter((item) => item.exchange === exchange)
      .map((item) => ({ ts: Date.parse(item.fundingTime), rate: item.fundingRate * 100 }))
      .filter(({ ts }) => Number.isFinite(ts) && ts <= to)
      .map(({ ts, rate }) => ({ ts: Math.round(ts / 60_000) * 60_000, rate }))
      .sort((a, b) => a.ts - b.ts),
  );
  const firstInPeriod = fullSeries.map((points) => points.findIndex(({ ts }) => ts >= from));
  const series = fullSeries.map((points, index) => firstInPeriod[index] < 0 ? [] : points.slice(firstInPeriod[index]));
  const intervals = fullSeries.map((points, index) => {
    const all = paymentIntervals(points, intervalHoursByExchange?.[allExchanges[index]]);
    return firstInPeriod[index] < 0 ? [] : all.slice(firstInPeriod[index]);
  });
  const currentStale = currentUpdatedAt == null || to - currentUpdatedAt > STALE_CURRENT_MS;
  const currents: (CurrentPoint | undefined)[] = allExchanges.map((exchange) => {
    const live = currentRates?.find((item) => item.exchange === exchange);
    return live && Number.isFinite(live.rate)
      ? { ts: to, rate: live.rate, intervalHours: live.intervalHours, nextFundingTime: live.nextFundingTime }
      : undefined;
  });

  const shortIndex = direction ? allExchanges.indexOf(direction.short as ExchangeType) : -1;
  const longIndex = direction ? allExchanges.indexOf(direction.long as ExchangeType) : -1;
  const pairView = shortIndex >= 0 && longIndex >= 0;
  const spreadView = view === "spread" && pairView;
  const cumulativeView = view === "cumulative" && pairView;
  const cumulativePoints: CumulativePoint[] = cumulativeView
    ? buildCumulativeSeries(fullSeries[shortIndex], fullSeries[longIndex], from)
    : [];
  const spreadPoints: SpreadPoint[] = spreadView
    ? buildSpreadSeries(fullSeries[shortIndex], fullSeries[longIndex], {
        short: intervalHoursByExchange?.[allExchanges[shortIndex]],
        long: intervalHoursByExchange?.[allExchanges[longIndex]],
      }).filter(({ ts }) => ts >= from)
    : [];
  const shortCurrent = spreadView ? currents[shortIndex] : undefined;
  const longCurrent = spreadView ? currents[longIndex] : undefined;
  const shortCurrentApr = shortCurrent ? annualize(shortCurrent.rate, shortCurrent.intervalHours) : null;
  const longCurrentApr = longCurrent ? annualize(longCurrent.rate, longCurrent.intervalHours) : null;
  const currentSpread = shortCurrentApr != null && longCurrentApr != null
    ? { ts: to, spread: shortCurrentApr - longCurrentApr } : undefined;
  const average = spreadView && averageSpread && Number.isFinite(averageSpread.value) ? averageSpread : null;

  const pointsInPeriod = spreadView ? spreadPoints.length
    : cumulativeView ? cumulativePoints.length
    : Math.max(0, ...series.map((points) => points.length));
  const values = spreadView
    ? [...spreadPoints.map(({ spread }) => spread), currentSpread?.spread, average?.value]
    : cumulativeView ? cumulativePoints.map(({ total }) => total)
    : [...series.flat(), ...currents].map((point) => point?.rate);
  let minValue = 0;
  let maxValue = 0;
  for (const value of values) {
    if (value == null) continue;
    minValue = Math.min(minValue, value);
    maxValue = Math.max(maxValue, value);
  }
  const { domain: valueDomain, ticks: valueTicks } = niceTicks(minValue, maxValue);
  const zeroIndex = valueTicks.indexOf(0);
  const valueStep = valueTicks[zeroIndex + 1] ?? Math.abs(valueTicks[zeroIndex - 1]);
  const [coefficient, exponent] = valueStep.toExponential().split("e");
  const valueFractionDigits = Math.max(spreadView ? 0 : 2, (coefficient.split(".")[1]?.length ?? 0) - Number(exponent));
  const formatValueTick = (value: number) => formatPercent(value, {
    minimumFractionDigits: valueFractionDigits,
    maximumFractionDigits: valueFractionDigits,
  });
  // Wide enough for the longest label (APR spreads reach "−15 000%").
  const yAxisWidth = Math.max(50, Math.ceil(Math.max(...valueTicks.map((value) => formatValueTick(value).length)) * 6.2) + 10);
  // The plot excludes the Y axis and the 20 px right margin.
  const plotWidth = Math.max(0, chartWidth - yAxisWidth - 20);
  const shortPeriod = periodDays <= 3;
  const stepHours = timeRange === "3d" && plotWidth < 360 ? 12 : tickStepHours[timeRange];
  const ticks = shortPeriod
    ? getUtcTicks(from, domainEnd, stepHours, plotWidth)
    : getTimeTicks(from, domainEnd, stepHours, plotWidth);
  const xOf = (ts: number, plot: PlotSize) => (ts - from) / (domainEnd - from) * plot.width;
  const yOf = (value: number, plot: PlotSize) => (valueDomain[1] - value) / (valueDomain[1] - valueDomain[0]) * plot.height;
  const plotMiddle = (valueDomain[0] + valueDomain[1]) / 2;

  const noHistory = series.every((points) => points.length === 0);
  const noPairData = (spreadView && spreadPoints.length === 0 && !currentSpread) || (cumulativeView && cumulativePoints.length <= 1);
  if (noHistory || noPairData) {
    return (
      <div className="flex items-center justify-center h-full" style={{ color: 'var(--tg-text-tertiary)' }}>
        <p className="panel-text">{noHistory ? "Нет исторических данных для отображения" : "Нет данных по обеим биржам за этот период"}</p>
      </div>
    );
  }

  const renderExchangesHover = (ts: number, plot: PlotSize): HoverView => {
    const atNow = currents.some((current) => current?.ts === ts);
    const rows = allExchanges.map((exchange, index) => {
      const presentation = getHistorySeriesPresentation(exchange, direction);
      const current = currents[index];
      if (atNow && current) {
        return {
          exchange, value: current.rate, hollow: true,
          row: { key: exchange, ...presentation, rate: current.rate, apr: annualize(current.rate, current.intervalHours),
            interval: current.intervalHours, note: nextPaymentNote(current, ts) },
        };
      }
      const pointIndex = findPayment(series[index], ts);
      const point = series[index][pointIndex];
      const interval = point ? intervals[index][pointIndex] : intervalHoursByExchange?.[exchange];
      return {
        exchange, value: point?.rate, hollow: false, ts: point?.ts,
        row: { key: exchange, ...presentation, rate: point?.rate, apr: point ? annualize(point.rate, interval) : null,
          interval, note: point && point.ts !== ts && hourFormatter.format(point.ts) },
      };
    });
    const short = rows.find(({ exchange }) => exchange === direction?.short)?.row.apr;
    const long = rows.find(({ exchange }) => exchange === direction?.long)?.row.apr;
    return {
      ...hoverTitle(ts, atNow, currentStale, currentUpdatedAt),
      rows: rows.map(({ row }) => row),
      footer: { label: "Спред APR", value: short != null && long != null ? short - long : null },
      bottom: rows.some(({ value }) => value != null && value > plotMiddle),
      markers: rows.map(({ exchange, value, hollow, row, ts: pointTs }) => value != null && (
        <circle key={exchange} r={4} fill={hollow ? "var(--tg-bg-secondary)" : row.color} stroke={hollow ? row.color : "#fff"} strokeWidth={hollow ? 2 : 1}
          cx={xOf(hollow ? ts : pointTs!, plot)} cy={yOf(value, plot)} />
      )),
    };
  };

  const renderSpreadHover = (ts: number, plot: PlotSize): HoverView => {
    const atNow = currentSpread?.ts === ts;
    const shortPresentation = getHistorySeriesPresentation(allExchanges[shortIndex], direction);
    const longPresentation = getHistorySeriesPresentation(allExchanges[longIndex], direction);
    let rows: TooltipRow[];
    let spread: number;
    if (atNow && currentSpread && shortCurrent && longCurrent) {
      spread = currentSpread.spread;
      rows = [
        { key: "short", ...shortPresentation, rate: shortCurrent.rate, apr: shortCurrentApr, interval: shortCurrent.intervalHours, note: nextPaymentNote(shortCurrent, ts) },
        { key: "long", ...longPresentation, rate: longCurrent.rate, apr: longCurrentApr, interval: longCurrent.intervalHours, note: nextPaymentNote(longCurrent, ts) },
      ];
    } else {
      const point = spreadPoints[findPayment(spreadPoints, ts)];
      spread = point.spread;
      rows = [
        { key: "short", ...shortPresentation, rate: point.short.rate, apr: point.short.apr, interval: point.short.intervalHours,
          note: point.short.ts !== ts && hourFormatter.format(point.short.ts) },
        { key: "long", ...longPresentation, rate: point.long.rate, apr: point.long.apr, interval: point.long.intervalHours,
          note: point.long.ts !== ts && hourFormatter.format(point.long.ts) },
      ];
    }
    const color = signColor(spread);
    return {
      ...hoverTitle(ts, atNow, currentStale, currentUpdatedAt),
      rows,
      footer: { label: "Спред APR", value: spread },
      bottom: spread > plotMiddle,
      markers: (
        <circle r={4} cx={xOf(ts, plot)} cy={yOf(spread, plot)}
          fill={atNow ? "var(--tg-bg-secondary)" : color} stroke={atNow ? color : "#fff"} strokeWidth={atNow ? 2 : 1} />
      ),
    };
  };

  const renderCumulativeHover = (ts: number, plot: PlotSize): HoverView => {
    const point = cumulativePoints[Math.max(0, findPayment(cumulativePoints, ts))];
    const signed = (value: number) => `${value > 0 ? "+" : ""}${formatHoverPercent(value, 4)}`;
    const payment = (value: number | undefined) => value != null && `выплата ${signed(value)}`;
    const color = signColor(point.total);
    const atStart = point.ts === from;
    return {
      title: atStart ? `Начало периода, ${dayFormatter.format(ts).replace(/\.$/, "")} ${hourFormatter.format(ts)}`
        : `${dayFormatter.format(ts).replace(/\.$/, "")}, ${hourFormatter.format(ts)}`,
      rows: [
        { key: "short", ...getHistorySeriesPresentation(allExchanges[shortIndex], direction),
          cells: [signed(point.short), "", payment(point.shortPayment)] },
        { key: "long", ...getHistorySeriesPresentation(allExchanges[longIndex], direction),
          cells: [signed(-point.long), "", payment(point.longPayment == null ? undefined : -point.longPayment)] },
      ],
      footer: { label: "Накоплено", value: point.total, text: signed(point.total) },
      bottom: point.total > plotMiddle,
      markers: <circle r={4} cx={xOf(point.ts, plot)} cy={yOf(point.total, plot)} fill={color} stroke="#fff" strokeWidth={1} />,
    };
  };

  const liveSegment = (key: string, last: { ts: number; value: number } | undefined, current: { ts: number; value: number },
    color: string, strokeWidth: number, dotColor = color) => {
    const segment = last ? [last, current] : [current];
    return (
      <Line
        key={key}
        type="linear"
        dataKey="value"
        data={segment}
        stroke={color}
        strokeWidth={strokeWidth}
        strokeDasharray="4 3"
        strokeOpacity={currentStale ? 0.35 : 0.7}
        dot={({ cx, cy, index: pointIndex }) => pointIndex === segment.length - 1
          ? <circle key="current" cx={cx} cy={cy} r={4} fill="var(--tg-bg-secondary)" stroke={dotColor}
              strokeWidth={2} strokeOpacity={currentStale ? 0.35 : 1} />
          : <g key={`point-${pointIndex}`} />}
        activeDot={false}
        isAnimationActive={false}
      />
    );
  };

  return (
    <div className="h-full flex flex-col">
      <div className="flex-1 min-h-0">
        <ResponsiveContainer width="100%" height="100%" onResize={setChartWidth}>
          <ComposedChart
            key={`${timeRange}-${spreadView ? "spread" : cumulativeView ? "cumulative" : "exchanges"}`}
            margin={{ top: 10, right: 20, bottom: 4, left: 0 }}
          >
            <CartesianGrid
              stroke="rgba(255, 255, 255, 0.07)"
              vertical={false}
              horizontal={true}
              syncWithTicks
            />
            <XAxis
              dataKey="ts"
              type="number"
              scale="time"
              domain={[from, domainEnd]}
              allowDataOverflow
              ticks={ticks}
              stroke="#9CA3AF"
              tick={shortPeriod ? ({ x, y, payload, index }) => {
                const time = new Date(payload.value);
                const previous = index > 0 ? new Date(ticks[index - 1]) : undefined;
                const showDate = previous?.toDateString() !== time.toDateString();
                return (
                  <text x={x} y={y} textAnchor="middle" dominantBaseline="hanging"
                    fontSize="var(--panel-caption-size)" fill="#9CA3AF">
                    <tspan x={x}>{hourFormatter.format(time)}</tspan>
                    {showDate && (
                      <tspan x={x} dy="1.15em" fill="var(--tg-text-secondary)">
                        {dayFormatter.format(time).replace(/\.$/, "")}
                      </tspan>
                    )}
                  </text>
                );
              } : { fontSize: "var(--panel-caption-size)" }}
              tickFormatter={(ts: number) => dayFormatter.format(ts).replace(/\.$/, "")}
              angle={0}
              textAnchor="middle"
              height={shortPeriod ? 36 : 24}
              interval={0}
              tickMargin={5}
            />
            <YAxis
              domain={valueDomain}
              ticks={valueTicks}
              interval={0}
              stroke="#9CA3AF"
              tick={{ fontSize: "var(--panel-caption-size)" }}
              tickFormatter={formatValueTick}
              width={yAxisWidth}
            />
            <ReferenceLine y={0} stroke="rgba(255, 255, 255, 0.25)" strokeDasharray="4 4" />
            <ReferenceLine x={to} stroke="rgba(255, 255, 255, 0.15)" />
            {cumulativeView ? [
              <ZeroSplitGradients key="gradients" id={gradientId} domain={valueDomain} />,
              <Area
                key="cumulative"
                type="linear"
                dataKey="total"
                data={cumulativePoints}
                baseValue={0}
                stroke={`url(#${gradientId}-stroke)`}
                strokeWidth={2.5}
                fill={`url(#${gradientId}-fill)`}
                fillOpacity={1}
                dot={pointsInPeriod <= 100 ? { r: 2, fill: `url(#${gradientId}-stroke)`, strokeWidth: 0 } : false}
                activeDot={false}
                animationDuration={500}
              />,
            ] : spreadView ? [
              <ZeroSplitGradients key="gradients" id={gradientId} domain={valueDomain} />,
              average && (
                <ReferenceLine
                  key="average"
                  y={average.value}
                  stroke="rgba(255, 255, 255, 0.55)"
                  strokeDasharray="6 4"
                />
              ),
              <Area
                key="spread"
                type="linear"
                dataKey="spread"
                data={spreadPoints}
                baseValue={0}
                stroke={`url(#${gradientId}-stroke)`}
                strokeWidth={2.5}
                fill={`url(#${gradientId}-fill)`}
                fillOpacity={1}
                dot={pointsInPeriod <= 100 ? { r: 2, fill: `url(#${gradientId}-stroke)`, strokeWidth: 0 } : false}
                activeDot={false}
                animationDuration={500}
              />,
              currentSpread && liveSegment(
                "spread-current",
                spreadPoints.length ? { ts: spreadPoints.at(-1)!.ts, value: spreadPoints.at(-1)!.spread } : undefined,
                { ts: currentSpread.ts, value: currentSpread.spread },
                "var(--tg-text-secondary)", 2, signColor(currentSpread.spread),
              ),
            ] : [
              ...allExchanges.map((exchange, index) => (
                <Line
                  key={exchange}
                  type="linear"
                  dataKey="rate"
                  data={series[index]}
                  stroke={getHistorySeriesPresentation(exchange, direction).color}
                  strokeWidth={exchange === direction?.short ? 3.5 : 2}
                  dot={pointsInPeriod <= 100 ? { r: exchange === direction?.short ? 2.5 : 2 } : false}
                  activeDot={false}
                  animationDuration={500}
                />
              )),
              ...allExchanges.map((exchange, index) => {
                const current = currents[index];
                if (!current) return null;
                const last = series[index].at(-1);
                return liveSegment(
                  `${exchange}-current`,
                  last && { ts: last.ts, value: last.rate },
                  { ts: current.ts, value: current.rate },
                  getHistorySeriesPresentation(exchange, direction).color,
                  exchange === direction?.short ? 3.5 : 2,
                );
              }),
            ]}
            <ChartHover
              from={from}
              to={domainEnd}
              snap={(ts) => spreadView
                ? findNearestTime([spreadPoints, currentSpread ? [currentSpread] : []], ts)
                : cumulativeView ? findNearestTime([cumulativePoints], ts)
                : findNearestTime([...series, currents.filter((point) => point != null)], ts)}
              render={spreadView ? renderSpreadHover : cumulativeView ? renderCumulativeHover : renderExchangesHover}
            />
          </ComposedChart>
        </ResponsiveContainer>
      </div>
      <div className="text-right leading-none pr-5" style={{ fontSize: "var(--panel-caption-size)", color: "var(--tg-text-secondary)" }}>
        {zone}
      </div>
    </div>
  );
};
