import type { HoverView, PlotSize, TooltipRow } from "./ChartHover";
import type { CurrentPoint, HistoryChart } from "./historyChartData";
import { formatDay, formatHour, formatHoverPercent, signColor } from "./historyChartFormat";
import { findNearestTime, findPayment, formatDuration } from "./historyChartModel";
import { getHistorySeriesPresentation } from "./historySeriesPresentation";
import { annualize } from "./spreadSeries";

/** Time the cursor snaps to: the nearest payment or live point of the current view. */
export function snapHover(chart: HistoryChart, ts: number) {
  if (chart.view === "spread") return findNearestTime([chart.spreadPoints, chart.currentSpread ? [chart.currentSpread] : []], ts);
  if (chart.view === "cumulative") return findNearestTime([chart.cumulativePoints], ts);
  return findNearestTime([...chart.series, chart.currents.filter((point) => point != null)], ts);
}

export function renderHover(chart: HistoryChart, ts: number, plot: PlotSize): HoverView {
  if (chart.view === "spread") return renderSpreadHover(chart, ts, plot);
  if (chart.view === "cumulative") return renderCumulativeHover(chart, ts, plot);
  return renderExchangesHover(chart, ts, plot);
}

function position(chart: HistoryChart, plot: PlotSize) {
  const { from, domainEnd, valueDomain } = chart;
  return {
    xOf: (ts: number) => (ts - from) / (domainEnd - from) * plot.width,
    yOf: (value: number) => (valueDomain[1] - value) / (valueDomain[1] - valueDomain[0]) * plot.height,
  };
}

function hoverTitle(chart: HistoryChart, ts: number, atNow: boolean) {
  return {
    title: atNow ? `Сейчас, ${formatHour(ts)}` : `${formatDay(ts)}, ${formatHour(ts)}`,
    subtitle: atNow && chart.currentStale && chart.currentUpdatedAt != null && `данные на ${formatHour(chart.currentUpdatedAt)}`,
  };
}

function nextPaymentNote(current: CurrentPoint, ts: number) {
  return current.nextFundingTime != null && `след. ${formatHour(current.nextFundingTime)} (${formatDuration(current.nextFundingTime - ts)})`;
}

function renderExchangesHover(chart: HistoryChart, ts: number, plot: PlotSize): HoverView {
  const { exchanges, direction, currents, series, intervals, transitions, intervalHoursByExchange } = chart;
  const { xOf, yOf } = position(chart, plot);
  const atNow = currents.some((current) => current?.ts === ts);
  const rows = exchanges.map((exchange, index) => {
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
        interval, transition: point ? transitions[index][pointIndex] : null, paidAt: point && point.ts !== ts && formatHour(point.ts) },
    };
  });
  const short = rows.find(({ exchange }) => exchange === direction?.short)?.row.apr;
  const long = rows.find(({ exchange }) => exchange === direction?.long)?.row.apr;
  return {
    ...hoverTitle(chart, ts, atNow),
    rows: rows.map(({ row }) => row),
    footer: { label: "Спред APR", value: short != null && long != null ? short - long : null },
    bottom: rows.some(({ value }) => value != null && value > chart.plotMiddle),
    markers: rows.map(({ exchange, value, hollow, row, ts: pointTs }) => value != null && (
      <circle key={exchange} r={4} fill={hollow ? "var(--tg-bg-secondary)" : row.color} stroke={hollow ? row.color : "#fff"} strokeWidth={hollow ? 2 : 1}
        cx={xOf(hollow ? ts : pointTs!)} cy={yOf(value)} />
    )),
  };
}

function renderSpreadHover(chart: HistoryChart, ts: number, plot: PlotSize): HoverView {
  const { exchanges, direction, shortIndex, longIndex, currentSpread, shortCurrent, longCurrent } = chart;
  const { xOf, yOf } = position(chart, plot);
  const atNow = currentSpread?.ts === ts;
  const shortPresentation = getHistorySeriesPresentation(exchanges[shortIndex], direction);
  const longPresentation = getHistorySeriesPresentation(exchanges[longIndex], direction);
  let rows: TooltipRow[];
  let spread: number;
  if (atNow && currentSpread && shortCurrent && longCurrent) {
    spread = currentSpread.spread;
    rows = [
      { key: "short", ...shortPresentation, rate: shortCurrent.rate, apr: chart.shortCurrentApr, interval: shortCurrent.intervalHours, note: nextPaymentNote(shortCurrent, ts) },
      { key: "long", ...longPresentation, rate: longCurrent.rate, apr: chart.longCurrentApr, interval: longCurrent.intervalHours, note: nextPaymentNote(longCurrent, ts) },
    ];
  } else {
    const point = chart.spreadPoints[findPayment(chart.spreadPoints, ts)];
    spread = point.spread;
    rows = [
      { key: "short", ...shortPresentation, rate: point.short.rate, apr: point.short.apr, interval: point.short.intervalHours, transition: point.short.transition,
        paidAt: point.short.ts !== ts && formatHour(point.short.ts) },
      { key: "long", ...longPresentation, rate: point.long.rate, apr: point.long.apr, interval: point.long.intervalHours, transition: point.long.transition,
        paidAt: point.long.ts !== ts && formatHour(point.long.ts) },
    ];
  }
  const color = signColor(spread);
  return {
    ...hoverTitle(chart, ts, atNow),
    rows,
    footer: { label: "Спред APR", value: spread },
    bottom: spread > chart.plotMiddle,
    markers: (
      <circle r={4} cx={xOf(ts)} cy={yOf(spread)}
        fill={atNow ? "var(--tg-bg-secondary)" : color} stroke={atNow ? color : "#fff"} strokeWidth={atNow ? 2 : 1} />
    ),
  };
}

function renderCumulativeHover(chart: HistoryChart, ts: number, plot: PlotSize): HoverView {
  const { exchanges, direction, shortIndex, longIndex, cumulativePoints } = chart;
  const { xOf, yOf } = position(chart, plot);
  const point = cumulativePoints[Math.max(0, findPayment(cumulativePoints, ts))];
  const signed = (value: number) => `${value > 0 ? "+" : ""}${formatHoverPercent(value, 4)}`;
  const payment = (value: number | undefined) => value != null && `выплата ${signed(value)}`;
  const color = signColor(point.total);
  const atStart = point.ts === chart.from;
  return {
    title: atStart ? `Начало периода, ${formatDay(ts)} ${formatHour(ts)}` : `${formatDay(ts)}, ${formatHour(ts)}`,
    rows: [
      { key: "short", ...getHistorySeriesPresentation(exchanges[shortIndex], direction),
        cells: [signed(point.short), "", payment(point.shortPayment)] },
      { key: "long", ...getHistorySeriesPresentation(exchanges[longIndex], direction),
        cells: [signed(-point.long), "", payment(point.longPayment == null ? undefined : -point.longPayment)] },
    ],
    footer: { label: "Накоплено", value: point.total, text: signed(point.total) },
    bottom: point.total > chart.plotMiddle,
    markers: <circle r={4} cx={xOf(point.ts)} cy={yOf(point.total)} fill={color} stroke="#fff" strokeWidth={1} />,
  };
}
