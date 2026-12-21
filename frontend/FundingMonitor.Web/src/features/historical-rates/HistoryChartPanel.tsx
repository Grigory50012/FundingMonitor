import React from "react";
import {
  ComposedChart,
  Line,
  Area,
  XAxis,
  YAxis,
  CartesianGrid,
  ResponsiveContainer,
  ReferenceLine,
} from "recharts";
import { formatPercent } from "../../shared/lib/format";
import type { HistoricalFundingRateDto, ExchangeType } from "../../types";
import { TIME_RANGES, type TimeRangeType } from "../../types/history";
import { ChartHover } from "./ChartHover";
import { buildHistoryChart, type AverageSpread, type CurrentFundingRate, type HistoryChartView } from "./historyChartData";
import { formatDay, formatHour, signColor } from "./historyChartFormat";
import { renderHover, snapHover } from "./historyChartHover";
import { getXTicks, groupIntervalMarks, intervalMarkColor, isShortPeriod, intervalLabelWidth, layoutIntervalLabels, valueAxisWidth, valueTickDigits, type IntervalMark, type SpecialRateMark } from "./historyChartModel";
import { IntervalMarkLabel } from "./IntervalMarkLabel";
import { SpecialRateMarkers } from "./SpecialRateMarkers";
import { getHistorySeriesPresentation, type HistoryDirection } from "./historySeriesPresentation";
import { ZeroSplitGradients } from "./ZeroSplitGradients";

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
  averageSpread?: AverageSpread | null;
  /** Interval changes of the pair's exchanges: thin dashed lines with "4ч → 1ч". */
  intervalMarks?: readonly IntervalMark[];
  /** One-off rates for corporate events (dividends), left out of the lines: a star on the line, details in the tooltip. */
  specialRates?: readonly SpecialRateMark[];
  /** When the user entered the position (ms): a line marked «вход», or a note at the left edge when it is before the
   *  period. */
  entryAt?: number | null;
  /** Start of the chart instead of the period, e.g. the entry with «с входа» on. */
  rangeStart?: number | null;
}

/** Right margin of the chart; the plot is the chart width minus the Y axis and this margin. */
const RIGHT_MARGIN = 20;
const AXIS_COLOR = "#9CA3AF";
const zoneFormatter = new Intl.DateTimeFormat("en", { timeZoneName: "shortOffset" });
const entryFormatter = new Intl.DateTimeFormat("ru", { day: "2-digit", month: "2-digit", hour: "2-digit", minute: "2-digit" });
const ENTRY_COLOR = "var(--accent)";
const DAY_MS = 86_400_000;

/** "UTC+3", or the zone name when the offset changes within the period. */
function zoneLabel(from: number, to: number) {
  return new Date(from).getTimezoneOffset() === new Date(to).getTimezoneOffset()
    ? zoneFormatter.formatToParts(to).find((part) => part.type === "timeZoneName")?.value.replace("GMT", "UTC")
    : zoneFormatter.resolvedOptions().timeZone;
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
  intervalMarks = [],
  specialRates = [],
  entryAt = null,
  rangeStart = null,
}) => {
  const gradientId = React.useId().replace(/:/g, "");
  const [chartWidth, setChartWidth] = React.useState(0);
  // Re-render once a minute so "now" and the live-rate segment move forward.
  const [, setMinuteTick] = React.useState(0);
  React.useEffect(() => {
    const id = window.setInterval(() => setMinuteTick((tick) => tick + 1), 60_000);
    return () => window.clearInterval(id);
  }, []);

  const now = Date.now();
  // A chart from `rangeStart` is as long as it lasts; its ticks are those of the shortest period that covers it.
  const rangeDays = rangeStart != null && rangeStart < now ? (now - rangeStart) / DAY_MS : null;
  const tickRange = rangeDays == null ? timeRange
    : (TIME_RANGES.find((range) => range.days >= rangeDays) ?? TIME_RANGES[TIME_RANGES.length - 1]).value;
  const periodDays = rangeDays ?? TIME_RANGES.find((range) => range.value === timeRange)?.days ?? 30;
  const chart = buildHistoryChart({
    data, selectedExchanges, direction, periodDays, intervalHoursByExchange,
    currentRates, currentUpdatedAt, view, averageSpread, specialRates, entryAt,
    rangeStart: rangeDays == null ? null : rangeStart, now,
  });
  const { from, to, domainEnd, valueDomain, valueTicks } = chart;

  const valueFractionDigits = valueTickDigits(valueTicks, chart.view === "spread" ? 0 : 2);
  const formatValueTick = (value: number) => formatPercent(value, {
    minimumFractionDigits: valueFractionDigits,
    maximumFractionDigits: valueFractionDigits,
  });
  const yAxisWidth = valueAxisWidth(valueTicks.map(formatValueTick));
  const plotWidth = Math.max(0, chartWidth - yAxisWidth - RIGHT_MARGIN);
  const shortPeriod = isShortPeriod(periodDays);
  const ticks = getXTicks(tickRange, periodDays, from, domainEnd, plotWidth);

  if (chart.empty) {
    return (
      <div className="flex items-center justify-center h-full" style={{ color: 'var(--tg-text-tertiary)' }}>
        <p className="panel-text">{chart.empty}</p>
      </div>
    );
  }

  // Dashed segment from the last payment to the live rate at "now", faded when the live data is stale.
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
        strokeOpacity={chart.currentStale ? 0.35 : 0.7}
        dot={({ cx, cy, index: pointIndex }) => pointIndex === segment.length - 1
          ? <circle key="current" cx={cx} cy={cy} r={4} fill="var(--tg-bg-secondary)" stroke={dotColor}
              strokeWidth={2} strokeOpacity={chart.currentStale ? 0.35 : 1} />
          : <g key={`point-${pointIndex}`} />}
        activeDot={false}
        isAnimationActive={false}
      />
    );
  };

  // Spread and cumulative share the look: an area coloured above and below zero.
  const zeroSplitArea = {
    type: "linear",
    baseValue: 0,
    stroke: `url(#${gradientId}-stroke)`,
    strokeWidth: 2.5,
    fill: `url(#${gradientId}-fill)`,
    fillOpacity: 1,
    dot: chart.pointsInPeriod <= 100 ? { r: 2, fill: `url(#${gradientId}-stroke)`, strokeWidth: 0 } : false,
    activeDot: false,
    animationDuration: 500,
  } as const;

  const lastSpread = chart.spreadPoints.at(-1);
  const colorOf = (exchange: string) => getHistorySeriesPresentation(exchange as ExchangeType, direction).color;
  const markGroups = groupIntervalMarks(intervalMarks, from, domainEnd);
  const markPlacements = layoutIntervalLabels(markGroups, {
    xOf: (ts) => yAxisWidth + (ts - from) / (domainEnd - from) * plotWidth,
    plotRight: yAxisWidth + plotWidth,
    textWidth: intervalLabelWidth,
  });

  return (
    <div className="h-full flex flex-col">
      <div className="flex-1 min-h-0">
        <ResponsiveContainer width="100%" height="100%" onResize={setChartWidth}>
          <ComposedChart
            key={`${rangeDays == null ? timeRange : "entry"}-${chart.view}`}
            margin={{ top: 10, right: RIGHT_MARGIN, bottom: 4, left: 0 }}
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
              stroke={AXIS_COLOR}
              // Short periods: hours, with the date under the first hour of each day.
              tick={shortPeriod ? ({ x, y, payload, index }) => {
                const time = new Date(payload.value);
                const previous = index > 0 ? new Date(ticks[index - 1]) : undefined;
                const showDate = previous?.toDateString() !== time.toDateString();
                return (
                  <text x={x} y={y} textAnchor="middle" dominantBaseline="hanging"
                    fontSize="var(--panel-caption-size)" fill={AXIS_COLOR}>
                    <tspan x={x}>{formatHour(time)}</tspan>
                    {showDate && (
                      <tspan x={x} dy="1.15em" fill="var(--tg-text-secondary)">
                        {formatDay(time)}
                      </tspan>
                    )}
                  </text>
                );
              } : { fontSize: "var(--panel-caption-size)" }}
              tickFormatter={(ts: number) => formatDay(ts)}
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
              stroke={AXIS_COLOR}
              tick={{ fontSize: "var(--panel-caption-size)" }}
              tickFormatter={formatValueTick}
              width={yAxisWidth}
            />
            <ReferenceLine y={0} stroke="rgba(255, 255, 255, 0.25)" strokeDasharray="4 4" />
            <ReferenceLine x={to} stroke="rgba(255, 255, 255, 0.15)" />
            {entryAt != null && entryAt <= domainEnd && (entryAt >= from ? (
              <ReferenceLine x={entryAt} stroke={ENTRY_COLOR} strokeOpacity={0.8}
                label={{ value: "вход", position: "insideBottomLeft", fill: ENTRY_COLOR, fontSize: "var(--panel-caption-size)" }} />
            ) : (
              // Entry before the period: only a note at the left edge, so a longer period is chosen to see it.
              <ReferenceLine x={from} stroke="none"
                label={{ value: `← вход ${entryFormatter.format(entryAt)}`, position: "insideBottomLeft", fill: ENTRY_COLOR, fontSize: "var(--panel-caption-size)" }} />
            ))}
            {markGroups.map((group, index) => (
              <ReferenceLine key={`interval-${group.ts}`} x={group.ts} stroke={intervalMarkColor(group, colorOf)}
                strokeDasharray="3 3" strokeOpacity={0.6}
                label={<IntervalMarkLabel group={group} colorOf={colorOf} placement={markPlacements[index]} />} />
            ))}
            {chart.view === "cumulative" ? [
              <ZeroSplitGradients key="gradients" id={gradientId} domain={valueDomain} />,
              <Area key="cumulative" dataKey="total" data={chart.cumulativePoints} {...zeroSplitArea} />,
            ] : chart.view === "spread" ? [
              <ZeroSplitGradients key="gradients" id={gradientId} domain={valueDomain} />,
              chart.average && (
                <ReferenceLine
                  key="average"
                  y={chart.average.value}
                  stroke="rgba(255, 255, 255, 0.55)"
                  strokeDasharray="6 4"
                />
              ),
              <Area key="spread" dataKey="spread" data={chart.spreadPoints} {...zeroSplitArea} />,
              chart.currentSpread && liveSegment(
                "spread-current",
                lastSpread ? { ts: lastSpread.ts, value: lastSpread.spread } : undefined,
                { ts: chart.currentSpread.ts, value: chart.currentSpread.spread },
                "var(--tg-text-secondary)", 2, signColor(chart.currentSpread.spread),
              ),
            ] : [
              ...chart.exchanges.map((exchange, index) => (
                <Line
                  key={exchange}
                  type="linear"
                  dataKey="rate"
                  data={chart.series[index]}
                  stroke={getHistorySeriesPresentation(exchange, direction).color}
                  strokeWidth={exchange === direction?.short ? 3.5 : 2}
                  dot={chart.pointsInPeriod <= 100 ? { r: exchange === direction?.short ? 2.5 : 2 } : false}
                  activeDot={false}
                  animationDuration={500}
                />
              )),
              ...chart.exchanges.map((exchange, index) => {
                const current = chart.currents[index];
                if (!current) return null;
                const last = chart.series[index].at(-1);
                return liveSegment(
                  `${exchange}-current`,
                  last && { ts: last.ts, value: last.rate },
                  { ts: current.ts, value: current.rate },
                  getHistorySeriesPresentation(exchange, direction).color,
                  exchange === direction?.short ? 3.5 : 2,
                );
              }),
            ]}
            <SpecialRateMarkers points={chart.specialPoints} from={from} to={domainEnd} valueDomain={valueDomain}
              colorOf={(point) => chart.view === "exchanges" ? colorOf(point.mark.exchange) : signColor(point.value)} />
            <ChartHover
              from={from}
              to={domainEnd}
              snap={(ts) => snapHover(chart, ts)}
              render={(ts, plot) => renderHover(chart, ts, plot)}
            />
          </ComposedChart>
        </ResponsiveContainer>
      </div>
      <div className="text-right leading-none pr-5" style={{ fontSize: "var(--panel-caption-size)", color: "var(--tg-text-secondary)" }}>
        {zoneLabel(from, to)}
      </div>
    </div>
  );
};
