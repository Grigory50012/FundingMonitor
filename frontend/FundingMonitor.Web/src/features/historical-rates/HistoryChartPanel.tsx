import { formatNumber, formatPercent } from "../../shared/lib/format";
import React from "react";
import {
  LineChart,
  Line,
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

interface HistoryPanelProps {
  data: HistoricalFundingRateDto[];
  selectedExchanges: ExchangeType[];
  direction: HistoryDirection;
  timeRange?: TimeRangeType;
  intervalHoursByExchange?: Partial<Record<ExchangeType, number>>;
  /** Live funding rates of the selected pair (rate in percent per payment). */
  currentRates?: CurrentFundingRate[];
  /** When the live rates were fetched (ms); older than 3 minutes is shown as stale. */
  currentUpdatedAt?: number;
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

type HistoryPoint = { ts: number; rate: number };
type CurrentPoint = HistoryPoint & { intervalHours: number | null; nextFundingTime: number | null };
type HoverSeries = { exchange: ExchangeType; points: HistoryPoint[]; intervalHours?: number; current?: CurrentPoint };

function findPayment(points: HistoryPoint[], ts: number) {
  let lo = 0;
  let hi = points.length;
  while (lo < hi) {
    const mid = Math.floor((lo + hi) / 2);
    if (points[mid].ts <= ts) lo = mid + 1;
    else hi = mid;
  }
  return lo - 1;
}

function findNearestPaymentTime(series: HoverSeries[], ts: number) {
  let nearest: number | undefined;
  let nearestDistance = Infinity;
  for (const { points, current } of series) {
    const index = findPayment(points, ts);
    for (const point of [points[index], points[index + 1], current]) {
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

function formatDuration(ms: number) {
  const minutes = Math.max(0, Math.round(ms / 60_000));
  if (minutes < 60) return `${minutes}м`;
  const rest = minutes % 60;
  return rest ? `${Math.floor(minutes / 60)}ч ${rest}м` : `${minutes / 60}ч`;
}

function HistoryHover({ series, direction, from, to, rateDomain, currentUpdatedAt, currentStale }: {
  series: HoverSeries[];
  direction: HistoryDirection;
  from: number;
  to: number;
  rateDomain: [number, number];
  currentUpdatedAt?: number;
  currentStale: boolean;
}) {
  const plot = usePlotArea();
  const [cursor, setCursor] = React.useState<{ x: number; y: number } | null>(null);
  const tooltipRef = React.useRef<HTMLDivElement>(null);
  const inside = plot && cursor && cursor.x >= 0 && cursor.x <= plot.width && cursor.y >= 0 && cursor.y <= plot.height;
  const ts = plot && cursor && inside && plot.width > 0
    ? findNearestPaymentTime(series, from + cursor.x / plot.width * (to - from))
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
  const atNow = ts != null && series.some(({ current }) => current?.ts === ts);
  const rows = series.map(({ points, exchange, intervalHours, current }) => {
    if (atNow && current) {
      const interval = current.intervalHours ?? undefined;
      const apr = interval != null && interval > 0 ? current.rate * (24 / interval) * 365 : undefined;
      return {
        exchange, point: { ts: current.ts, rate: current.rate }, interval, apr,
        next: current.nextFundingTime, isCurrent: true, ...getHistorySeriesPresentation(exchange, direction),
      };
    }
    const index = ts == null ? -1 : findPayment(points, ts);
    const point = points[index];
    const interval = !point || points.length === 1 ? intervalHours
      : (index > 0 ? point.ts - points[index - 1].ts : points[1].ts - point.ts) / 3_600_000;
    const apr = point && interval != null && interval > 0 ? point.rate * (24 / interval) * 365 : undefined;
    return { exchange, point, interval, apr, next: null, isCurrent: false, ...getHistorySeriesPresentation(exchange, direction) };
  }).sort((a, b) => Number(b.exchange === direction?.short) - Number(a.exchange === direction?.short));
  const plotMiddleRate = (rateDomain[0] + rateDomain[1]) / 2;
  const placeTooltipAtBottom = rows.some(({ point }) => point != null && point.rate > plotMiddleRate);
  const short = rows.find(({ exchange }) => exchange === direction?.short)?.apr;
  const long = rows.find(({ exchange }) => exchange === direction?.long)?.apr;
  const spread = short != null && long != null ? short - long : undefined;
  const spreadColor = spread == null || spread === 0 ? "var(--tg-text-secondary)"
    : spread > 0 ? "var(--tg-positive)" : "var(--tg-negative)";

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
      {ts != null && (
        <g pointerEvents="none">
          <line x1={cursorX} x2={cursorX} y1={0} y2={plot.height} stroke="rgba(255,255,255,0.3)" strokeWidth={1} />
          {rows.map(({ exchange, point, color, isCurrent }) => point && (
            <circle key={exchange} r={4} fill={isCurrent ? "var(--tg-bg-secondary)" : color} stroke={isCurrent ? color : "#fff"} strokeWidth={isCurrent ? 2 : 1}
              cx={(point.ts - from) / (to - from) * plot.width}
              cy={(rateDomain[1] - point.rate) / (rateDomain[1] - rateDomain[0]) * plot.height}
            />
          ))}
          <foreignObject width={plot.width} height={plot.height} style={{ pointerEvents: "none" }}>
            <div ref={tooltipRef}
              className={`absolute ${placeTooltipAtBottom ? "bottom-2" : "top-2"} max-w-full overflow-hidden rounded-md border border-white/12 p-2 text-xs tabular-nums`}
              style={{ maxHeight: "calc(100% - 8px)", backgroundColor: "#262626", color: "var(--tg-text)", boxShadow: "0 4px 12px rgb(0 0 0 / 40%)" }}>
              <div className="mb-1">
                {atNow ? `Сейчас, ${hourFormatter.format(ts)}` : `${dayFormatter.format(ts).replace(/\.$/, "")}, ${hourFormatter.format(ts)}`}
                {atNow && currentStale && currentUpdatedAt != null && (
                  <span className="ml-2 text-[11px] text-[var(--tg-text-secondary)]">данные на {hourFormatter.format(currentUpdatedAt)}</span>
                )}
              </div>
              <div className="grid grid-cols-[auto_auto_auto_auto] items-baseline gap-x-2 gap-y-1">
                {rows.map(({ exchange, label, point, interval, apr, color, isCurrent, next }) => (
                  <React.Fragment key={exchange}>
                    <span className="whitespace-nowrap" style={{ color }}>{label}</span>
                    {point ? (
                      <>
                        <span className="text-right">{formatHoverPercent(point.rate, 4)}</span>
                        <span className="whitespace-nowrap text-right">{apr == null ? "—" : formatApr(apr)}</span>
                        <span className="whitespace-nowrap text-right text-[11px] text-[var(--tg-text-secondary)]">
                          {isCurrent
                            ? next != null && `след. ${hourFormatter.format(next)} (${formatDuration(next - ts)})`
                            : point.ts !== ts && hourFormatter.format(point.ts)}
                          {interval != null && interval > 0 && ` · ${formatNumber(interval)}ч`}
                        </span>
                      </>
                    ) : <span className="col-span-3 text-right text-[var(--tg-text-secondary)]">нет данных</span>}
                  </React.Fragment>
                ))}
              </div>
              <div className="mt-1 flex justify-between gap-2 border-t border-white/10 pt-1 font-semibold">
                <span>Спред APR</span>
                <span style={{ color: spreadColor }}>{spread == null ? "—" : `${spread > 0 ? "+" : ""}${formatApr(spread)}`}</span>
              </div>
            </div>
          </foreignObject>
        </g>
      )}
    </g>
    </ZIndexLayer>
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
}) => {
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
  // The plot excludes the 50 px Y axis and the 20 px right margin.
  const plotWidth = Math.max(0, chartWidth - 70);
  const shortPeriod = periodDays <= 3;
  const stepHours = timeRange === "3d" && plotWidth < 360 ? 12 : tickStepHours[timeRange];
  const ticks = shortPeriod
    ? getUtcTicks(from, domainEnd, stepHours, plotWidth)
    : getTimeTicks(from, domainEnd, stepHours, plotWidth);
  const zone = new Date(from).getTimezoneOffset() === new Date(to).getTimezoneOffset()
    ? zoneFormatter.formatToParts(to).find((part) => part.type === "timeZoneName")?.value.replace("GMT", "UTC")
    : zoneFormatter.resolvedOptions().timeZone;

  const allExchanges = orderHistoryExchanges(selectedExchanges, direction);
  const series = allExchanges.map((exchange) =>
    data
      .filter((item) => item.exchange === exchange)
      .map((item) => ({ ts: Date.parse(item.fundingTime), rate: item.fundingRate * 100 }))
      .filter(({ ts }) => ts >= from && ts <= to)
      .map(({ ts, rate }) => ({ ts: Math.round(ts / 60_000) * 60_000, rate }))
      .sort((a, b) => a.ts - b.ts),
  );
  const currentStale = currentUpdatedAt == null || to - currentUpdatedAt > STALE_CURRENT_MS;
  const currents: (CurrentPoint | undefined)[] = allExchanges.map((exchange) => {
    const live = currentRates?.find((item) => item.exchange === exchange);
    return live && Number.isFinite(live.rate)
      ? { ts: to, rate: live.rate, intervalHours: live.intervalHours, nextFundingTime: live.nextFundingTime }
      : undefined;
  });
  const pointsInPeriod = Math.max(0, ...series.map((points) => points.length));
  let minRate = 0;
  let maxRate = 0;
  for (const points of [...series, currents.filter((point) => point != null)]) {
    for (const { rate } of points) {
      minRate = Math.min(minRate, rate);
      maxRate = Math.max(maxRate, rate);
    }
  }
  const { domain: rateDomain, ticks: rateTicks } = niceTicks(minRate, maxRate);
  const zeroIndex = rateTicks.indexOf(0);
  const rateStep = rateTicks[zeroIndex + 1] ?? Math.abs(rateTicks[zeroIndex - 1]);
  const [coefficient, exponent] = rateStep.toExponential().split("e");
  const rateFractionDigits = Math.max(2, (coefficient.split(".")[1]?.length ?? 0) - Number(exponent));
  if (data.length === 0) {
    return (
      <div className="flex items-center justify-center h-full" style={{ color: 'var(--tg-text-tertiary)' }}>
        <p className="panel-text">Нет исторических данных для отображения</p>
      </div>
    );
  }

  return (
    <div className="h-full flex flex-col">
      <div className="flex-1 min-h-0">
        <ResponsiveContainer width="100%" height="100%" onResize={setChartWidth}>
          <LineChart
            key={timeRange}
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
              domain={rateDomain}
              ticks={rateTicks}
              interval={0}
              stroke="#9CA3AF"
              tick={{ fontSize: "var(--panel-caption-size)" }}
              tickFormatter={(value) =>
                formatPercent(value, {
                  minimumFractionDigits: rateFractionDigits,
                  maximumFractionDigits: rateFractionDigits,
                })
              }
              width={50}
            />
            <ReferenceLine y={0} stroke="rgba(255, 255, 255, 0.25)" strokeDasharray="4 4" />
            <ReferenceLine x={to} stroke="rgba(255, 255, 255, 0.15)" />
            {allExchanges.map((exchange, index) => (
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
            ))}
            {allExchanges.map((exchange, index) => {
              const current = currents[index];
              if (!current) return null;
              const last = series[index].at(-1);
              const data = last ? [last, { ts: current.ts, rate: current.rate }] : [{ ts: current.ts, rate: current.rate }];
              const color = getHistorySeriesPresentation(exchange, direction).color;
              return (
                <Line
                  key={`${exchange}-current`}
                  type="linear"
                  dataKey="rate"
                  data={data}
                  stroke={color}
                  strokeWidth={exchange === direction?.short ? 3.5 : 2}
                  strokeDasharray="4 3"
                  strokeOpacity={currentStale ? 0.35 : 0.7}
                  dot={({ cx, cy, index: pointIndex }) => pointIndex === data.length - 1
                    ? <circle key="current" cx={cx} cy={cy} r={4} fill="var(--tg-bg-secondary)" stroke={color}
                        strokeWidth={2} strokeOpacity={currentStale ? 0.35 : 1} />
                    : <g key={`point-${pointIndex}`} />}
                  activeDot={false}
                  isAnimationActive={false}
                />
              );
            })}
            <HistoryHover
              series={series.map((points, index) => ({
                points,
                exchange: allExchanges[index],
                intervalHours: intervalHoursByExchange?.[allExchanges[index]],
                current: currents[index],
              }))}
              direction={direction}
              from={from}
              to={domainEnd}
              rateDomain={rateDomain}
              currentUpdatedAt={currentUpdatedAt}
              currentStale={currentStale}
            />
          </LineChart>
        </ResponsiveContainer>
      </div>
      <div className="text-right leading-none pr-5" style={{ fontSize: "var(--panel-caption-size)", color: "var(--tg-text-secondary)" }}>
        {zone}
      </div>
    </div>
  );
};
