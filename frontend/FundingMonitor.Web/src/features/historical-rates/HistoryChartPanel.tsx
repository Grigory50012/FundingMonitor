import { formatPercent } from "../../shared/lib/format";
import React from "react";
import {
  LineChart,
  Line,
  XAxis,
  YAxis,
  CartesianGrid,
  Tooltip,
  ResponsiveContainer,
  ReferenceLine,
} from "recharts";
import { getHistorySeriesPresentation, type HistoryDirection } from "./historySeriesPresentation";
import type { HistoricalFundingRateDto, ExchangeType } from "../../types";
import type { TimeRangeType } from "../../types/history";
import {
  buildHistoryChartData,


} from "./historyChartModel";

interface HistoryPanelProps {
  data: HistoricalFundingRateDto[];
  selectedExchanges: ExchangeType[];
  direction: HistoryDirection;
  timeRange?: TimeRangeType;
}

export const HistoryChartPanel: React.FC<HistoryPanelProps> = ({
  data,
  selectedExchanges,
  direction,
  timeRange = "1m",
}) => {
  const chartData = React.useMemo(
    () => buildHistoryChartData(data),
    [data],
  );

  const allExchanges = selectedExchanges;
  type TooltipDatum = {
    time?: string;
    xAxisLabel?: string;
    tooltipTime?: string;
    timestamp?: number;
    rawTime?: Date;
    [key: string]: number | string | Date | undefined;
  };
  type TooltipPayloadEntry = {
    payload?: TooltipDatum;
  };
  type TooltipPayload = TooltipPayloadEntry[];
  const CustomTooltip: React.FC<{ active?: boolean; payload?: TooltipPayload }>
    = ({ active, payload }) => {
    if (active && payload && payload.length) {
      const payloadData = payload[0]?.payload;
      const rawTime = payloadData?.rawTime as Date | undefined;
      const dateStr = rawTime
        ? new Date(rawTime).toLocaleString("ru-RU", {
            day: "2-digit",
            month: "2-digit",
            hour: "2-digit",
            minute: "2-digit",
          })
        : (payloadData?.tooltipTime ?? "00:00");

      return (
        <div className="rounded-md p-2 shadow-xl" style={{ backgroundColor: 'var(--tg-bg-secondary)', border: '1px solid var(--tg-border)' }}>
          <p className="panel-text mb-1 font-medium" style={{ color: 'var(--tg-text-secondary)' }}>{dateStr}</p>
          {/* Показываем все биржи, а не только те, что есть в payload */}
          {allExchanges.map((exchange) => {
            const value = payloadData ? (payloadData as { [key: string]: number | string | Date | undefined })[exchange] : undefined;
            if (typeof value !== "number") return null;

            const { label, color } = getHistorySeriesPresentation(exchange, direction);

            return (
              <div key={exchange} className="flex items-center gap-1.5 panel-text">
                <span className="w-2 h-2 rounded-full flex-shrink-0" style={{ backgroundColor: color }} />
                <span style={{ color: 'var(--tg-text-secondary)' }}>{label}:</span>
                <span
                  className="font-bold tabular-nums ml-auto"
                  style={{
                    color: value > 0 ? 'var(--tg-positive)' : value < 0 ? 'var(--tg-negative)' : 'var(--tg-text-tertiary)',
                  }}
                >
                  {formatPercent(value, { minimumFractionDigits: 4, maximumFractionDigits: 4 })}
                </span>
              </div>
            );
          })}
        </div>
      );
    }
    return null;
  };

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
        <ResponsiveContainer width="100%" height="100%">
          <LineChart
            key={timeRange}
            data={chartData}
            margin={{ top: 10, right: 20, bottom: 4, left: 0 }}
          >
            <CartesianGrid
              strokeDasharray="4 4"
              stroke="#4B5563"
              vertical={true}
              horizontal={true}
            />
            <XAxis
              dataKey="time"
              stroke="#9CA3AF"
              tick={{ fontSize: "var(--panel-caption-size)" }}
              tickFormatter={(_value, index) => {
                const point = chartData[index];
                return point?.xAxisLabel || "";
              }}
              angle={-45}
              textAnchor="end"
              height={60}
              interval={0}
              tickMargin={10}
            />
            <YAxis
              stroke="#9CA3AF"
              tick={{ fontSize: "var(--panel-caption-size)" }}
              tickFormatter={(value) => formatPercent(value)}
              width={50}
            />
            <Tooltip content={<CustomTooltip />} />
            <ReferenceLine y={0} stroke="#9CA3AF" strokeDasharray="4 4" />
            {allExchanges.map((exchange) => (
              <Line
                key={exchange}
                type="stepAfter"
                dataKey={exchange}
                stroke={getHistorySeriesPresentation(exchange, direction).color}
                strokeWidth={2.5}
                dot={false}
                activeDot={{ r: 7, strokeWidth: 2 }}
                connectNulls={true}
                animationDuration={500}
              />
            ))}
          </LineChart>
        </ResponsiveContainer>
      </div>

    </div>
  );
};
