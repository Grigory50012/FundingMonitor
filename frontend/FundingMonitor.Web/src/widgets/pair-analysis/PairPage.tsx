import { useEffect, useMemo } from "react";
import { useLocation, useNavigate, useParams, useSearchParams } from "react-router";
import { filterHistoryByExchange } from "../../features/historical-rates/historyChartModel";
import { SegmentedControl } from "../../shared/ui/SegmentedControl";
import { ExchangeLink } from "../../entities/exchange/ExchangeLink";
import { ArbitrageTable, type ArbitrageRow } from "../../features/arbitrage/ArbitrageTable";
import { useArbitrageRates } from "../../features/arbitrage/useArbitrageRates";
import { useFuturesArbitrage } from "../../features/arbitrage/useFuturesArbitrage";
import { HistoryAprSummary } from "../../features/historical-rates/HistoryAprSummary";
import { calculateAprStats } from "../../features/historical-rates/aprStats";
import { HistoryChartPanel as HistoryPanel, type CurrentFundingRate, type HistoryChartView } from "../../features/historical-rates/HistoryChartPanel";
import { useHistoryRates } from "../../features/historical-rates/useHistoryRates";
import { useLocalStorage } from "../../shared/hooks/useLocalStorage";
import { STORAGE_KEYS } from "../../config/storageKeys";
import { Panel } from "../../shared/ui/Panel";
import { Spinner } from "../../shared/ui/Spinner";
import { formatNumber, formatPercent } from "../../shared/lib/format";
import { PERIODS, type ExchangeType } from "../../types";
import { TIME_RANGES, type TimeRangeType } from "../../types/history";
import { startDashboardRefresh } from "../dashboard/dashboardRefresh";
import { arbitragePath, findPairRow, normalizePairSymbol, parseTab, readPairRouteState, type PairKey } from "./pairRoute";

const EXCHANGES: readonly string[] = ["Binance", "Bybit", "OKX"] satisfies ExchangeType[];

function getFundingLegs(row: ArbitrageRow) {
  return [
    { exchange: row.exchangeA, symbol: row.symbolA, url: row.exchangeAUrl, intervalHours: "fundingIntervalHoursA" in row ? row.fundingIntervalHoursA : null, nextFundingTime: "nextFundingTimeA" in row ? row.nextFundingTimeA : null },
    { exchange: row.exchangeB, symbol: row.symbolB, url: row.exchangeBUrl, intervalHours: "fundingIntervalHoursB" in row ? row.fundingIntervalHoursB : null, nextFundingTime: "nextFundingTimeB" in row ? row.nextFundingTimeB : null },
  ];
}

function sameName(a: string | null | undefined, b: string) {
  return a?.trim().toUpperCase() === b.trim().toUpperCase();
}

function getFallbackTradeUrl(exchange: string, symbol: string) {
  const base = /^([A-Z0-9]+)-USDT$/.exec(symbol)?.[1];
  if (!base) return undefined;
  switch (exchange) {
    case "Binance": return `https://www.binance.com/en/futures/${base}USDT`;
    case "Bybit": return `https://www.bybit.com/trade/usdt/${base}USDT`;
    case "OKX": return `https://www.okx.com/en/trade-swap/${base.toLowerCase()}-usdt-swap`;
    default: return undefined;
  }
}

const intervalChangeDay = new Intl.DateTimeFormat("ru", { day: "numeric", month: "short" });
const intervalChangeTime = new Intl.DateTimeFormat("ru", { hour: "2-digit", minute: "2-digit" });

function formatIntervalChange(ts: number, previousMinutes: number, nextMinutes: number) {
  const day = intervalChangeDay.format(ts).replace(/\.$/, "");
  return `${day} ${intervalChangeTime.format(ts)}: ${formatNumber(previousMinutes / 60)}ч → ${formatNumber(nextMinutes / 60)}ч`;
}

function getIntervalChanges(payments: number[], gaps: number[], periodStart: number) {
  let confirmed: number | undefined;
  const changes: string[] = [];
  for (let index = 1; index < gaps.length; index++) {
    const minutes = gaps[index];
    if (minutes !== gaps[index - 1] || minutes === confirmed) continue;

    const ts = payments[index - 1] * 60_000;
    if (confirmed != null && ts >= periodStart) {
      changes.push(formatIntervalChange(ts, confirmed, minutes));
    }
    confirmed = minutes;
  }
  return changes;
}

/** Analysis of one pair: its live row on top, then the funding history and APR of both legs. */
export function PairPage() {
  const params = useParams();
  const [searchParams] = useSearchParams();
  const location = useLocation();
  const navigate = useNavigate();
  const tab = parseTab(searchParams.get("tab"));
  const pair: PairKey = {
    symbol: normalizePairSymbol(params.symbol ?? ""),
    exchangeA: EXCHANGES.find((exchange) => sameName(params.exchangeA, exchange)) ?? "",
    exchangeB: EXCHANGES.find((exchange) => sameName(params.exchangeB, exchange)) ?? "",
  };
  const validPair = Boolean(pair.symbol && pair.exchangeA && pair.exchangeB && pair.exchangeA !== pair.exchangeB);
  const coin = pair.symbol.replace(/-USDT$/, "");
  const exchanges = useMemo(() => [pair.exchangeA, pair.exchangeB] as ExchangeType[], [pair.exchangeA, pair.exchangeB]);
  const routeState = readPairRouteState(location.state);

  // Every row of the coin, without the main table's filters: the pair stays visible even if they hide it.
  const fundingRows = useArbitrageRates({ symbol: pair.symbol }, validPair);
  const refreshFunding = fundingRows.refresh;
  useEffect(() => startDashboardRefresh(() => {
    if (validPair) void refreshFunding({ cancelRefetch: false });
  }), [validPair, refreshFunding]);
  const futuresRows = useFuturesArbitrage({ symbol: pair.symbol }, validPair && tab === "futures", true);
  const fundingRow = findPairRow(fundingRows.data, pair);
  const futuresRow = findPairRow(futuresRows.data ?? [], pair);
  const panelRow: ArbitrageRow | undefined = tab === "futures" ? futuresRow : fundingRow;
  const panelLoading = tab === "futures" ? futuresRows.isPending && validPair : fundingRows.isLoading;
  const directionRow = panelRow ?? fundingRow;
  const direction = directionRow ? { short: directionRow.shortExchange, long: directionRow.longExchange }
    : routeState.short && routeState.long ? { short: routeState.short, long: routeState.long } : null;
  // Exchange symbols (1000PEPE-USDT) come from the live row, else from the row the pair was opened from.
  const savedLegs = routeState.legs;
  const legSource = panelRow ?? fundingRow;
  const symbolByExchange: Record<string, string> = legSource
    ? { [legSource.exchangeA]: legSource.symbolA, [legSource.exchangeB]: legSource.symbolB }
    : Object.fromEntries((savedLegs ?? []).filter((leg) => leg.symbol).map((leg) => [leg.exchange, leg.symbol!]));
  const history = useHistoryRates(validPair ? {
    symbol: pair.symbol,
    symbolByExchange,
    exchanges,
    // The longest chart period and APR window (the APR table shows every window at once),
    // plus a day, so the payment before the window is known.
    days: Math.max(...PERIODS.map((period) => period.days)) + 1,
  } : undefined);
  const historyOpportunities = fundingRows.data;
  const historyOpportunitiesUpdatedAt = fundingRows.updatedAt;
  const [timeRange, setTimeRange] = useLocalStorage<TimeRangeType>(
    STORAGE_KEYS.timeRange,
    "1d",
    (value) => TIME_RANGES.some((range) => range.value === value),
  );
  const [chartView, setChartView] = useLocalStorage<HistoryChartView>(
    STORAGE_KEYS.historyViewMode,
    "spread",
    (value) => value === "spread" || value === "cumulative" || value === "exchanges",
  );

  // Back to the table as it was; a pair opened by a link has no table behind it.
  const goBack = () => {
    if (location.key !== "default") navigate(-1);
    else navigate(arbitragePath(tab));
  };

  const chartHistory = useMemo(() => filterHistoryByExchange(history.data, exchanges),
    [history.data, exchanges]);

  // APR is computed from the same history as the chart, over rolling windows.
  // Recomputed when the history changes and once a minute as the windows slide.
  const aprMinute = Math.floor(Date.now() / 60_000);
  const aprStats = useMemo(() => calculateAprStats(chartHistory, PERIODS, aprMinute * 60_000),
    [chartHistory, aprMinute]);

  const historySymbol = pair.symbol;
  const liveLegs = fundingRow ? getFundingLegs(fundingRow) : [];
  const periodDays = TIME_RANGES.find((range) => range.value === timeRange)?.days ?? 1;
  const now = Date.now();
  const periodStart = now - periodDays * 86_400_000;
  const historyLegs = direction ? [
    { role: "Short", exchange: direction.short },
    { role: "Long", exchange: direction.long },
  ].map((leg) => {
    const live = liveLegs.find(({ exchange }) => sameName(exchange, leg.exchange));
    const saved = savedLegs?.find(({ exchange }) => sameName(exchange, leg.exchange));
    const payments = [...new Set(history.data
      .filter(({ exchange }) => sameName(exchange, leg.exchange))
      .map(({ fundingTime }) => Math.round(Date.parse(fundingTime) / 60_000))
      .filter((minute) => Number.isFinite(minute) && minute * 60_000 <= now))].sort((a, b) => a - b);
    const gaps = payments.slice(1).map((payment, index) => payment - payments[index]);
    const lastMinutes = gaps.at(-1);
    const tableHours = live?.intervalHours ?? saved?.intervalHours;
    const currentMinutes = tableHours != null ? tableHours * 60 : lastMinutes;
    const changes = getIntervalChanges(payments, gaps, periodStart);
    const nextFundingTime = live?.nextFundingTime ? Date.parse(live.nextFundingTime) : NaN;
    if (live?.intervalHours != null && lastMinutes != null && lastMinutes !== live.intervalHours * 60 &&
      Number.isFinite(nextFundingTime) && nextFundingTime > (payments.at(-1) ?? 0) * 60_000) {
      changes.push(`с ${formatIntervalChange(nextFundingTime, lastMinutes, live.intervalHours * 60)} (по данным биржи)`);
    }

    return {
      ...leg,
      url: live?.url || saved?.url || getFallbackTradeUrl(leg.exchange, saved?.symbol ?? historySymbol),
      intervalHours: currentMinutes != null ? currentMinutes / 60 : undefined,
      intervalChanges: changes.join("; "),
    };
  }) : [];
  // Live rate per exchange: the rate of an exchange is the same in every pair, so
  // any row of the selected coin that contains it will do (even if the pair's
  // direction flipped or it is filtered out of the main table).
  const currentRates: CurrentFundingRate[] = exchanges.flatMap((exchange) => {
    const row = historyOpportunities.find((item) => sameName(item.symbol, historySymbol) &&
      (sameName(item.exchangeA, exchange) || sameName(item.exchangeB, exchange)));
    if (!row) return [];
    const isA = sameName(row.exchangeA, exchange);
    const nextFundingTime = Date.parse(isA ? row.nextFundingTimeA : row.nextFundingTimeB);
    return [{
      exchange,
      rate: (isA ? row.fundingRateA : row.fundingRateB) * 100,
      intervalHours: isA ? row.fundingIntervalHoursA : row.fundingIntervalHoursB,
      nextFundingTime: Number.isFinite(nextFundingTime) ? nextFundingTime : null,
    }];
  });
  const periodLabel = PERIODS.find((period) => period.days === periodDays)?.label;
  const averageShort = direction && aprStats.find((stat) => stat.period === periodLabel && sameName(stat.exchange, direction.short));
  const averageLong = direction && aprStats.find((stat) => stat.period === periodLabel && sameName(stat.exchange, direction.long));
  const averageSpread = averageShort && averageLong && periodLabel ? {
    value: averageShort.apr - averageLong.apr,
    total: averageShort.totalFundingRatePercent - averageLong.totalFundingRatePercent,
    label: periodLabel,
    partial: averageShort.partial || averageLong.partial,
  } : null;
  const shortInterval = historyLegs[0]?.intervalHours;
  const longInterval = historyLegs[1]?.intervalHours;
  const differentIntervals = shortInterval != null && longInterval != null && shortInterval !== longInterval;
  const intervalNotes = historyLegs.filter(({ intervalChanges }) => intervalChanges);

  const backButton = (
    <button type="button" className="dashboard-control whitespace-nowrap font-normal" onClick={goBack} title="К таблице арбитража">
      ← Арбитраж
    </button>
  );
  const errorMessage = history.error ?? (panelRow ? null : fundingRows.error);

  return (
    <div
      className="min-h-screen text-[var(--tg-text)]"
      style={{ backgroundColor: "var(--tg-bg)" }}
    >
      <main className="max-w-[1920px] mx-auto p-1.5 flex flex-col lg:h-dvh lg:min-h-[760px]">
        {errorMessage && (
          <div
            className="mb-1.5 p-3 rounded-lg"
            style={{
              backgroundColor: "rgba(229, 57, 53, 0.15)",
              border: "1px solid rgba(229, 57, 53, 0.3)",
              color: "var(--tg-negative)",
            }}
          >
            {errorMessage}
          </div>
        )}

        {/* The pair panel: the live situation. The row names the coin, legs and intervals, so history has no title. */}
        <Panel className="px-3 py-2 shrink-0">
          {!panelRow && (
            <div className="mb-2 flex flex-wrap items-center gap-3">
              {backButton}
              {!validPair && <h2 className="panel-title">Пара не найдена</h2>}
            </div>
          )}
          {!validPair ? (
            <p className="panel-text text-[var(--tg-text-secondary)]">
              В адресе нет монеты или двух разных бирж из Binance, Bybit, OKX.
            </p>
          ) : panelRow ? (
            <ArbitrageTable data={[panelRow]} futures={tab === "futures"} standalone symbolHeader={backButton} />
          ) : panelLoading ? (
            <div className="flex items-center gap-3 py-3 panel-text text-[var(--tg-text-secondary)]" role="status">
              <Spinner className="h-5 w-5" /> Загрузка пары...
            </div>
          ) : (
            <p className="mb-2 panel-text text-[var(--tg-text-secondary)]">
              {coin}: сейчас у пары нет арбитража{tab === "futures" ? " по цене" : " — ставки бирж равны или у одной из бирж нет данных"}. История ниже.
            </p>
          )}

        </Panel>

        {/* History panel: its switches sit over the chart, apart from the live row they do not change. */}
        {validPair && (
        <Panel className="mt-1.5 p-3 flex flex-col min-h-[520px] lg:min-h-0 lg:flex-1">
          <section aria-label={`История ставок финансирования — ${coin}`} className="flex flex-col min-w-0 flex-1 min-h-0">
            {/* Chart view and its summary on the left, period on the right. */}
            <div className="mb-2 flex flex-wrap items-center justify-between gap-3">
                  <div className="flex flex-wrap items-center gap-3">
                  {direction && (
                    <SegmentedControl
                      ariaLabel="Вид графика"
                      value={chartView}
                      onChange={setChartView}
                      options={[
                        { value: "spread", label: "Спред", title: "Спред APR: Short − Long" },
                        { value: "cumulative", label: "Накоплено", title: "Сколько пара заработала на фандинге с начала периода, % от размера позиции (без комиссий)" },
                        { value: "exchanges", label: "Биржи", title: "Ставки каждой биржи" },
                      ]}
                    />
                  )}
                  {direction && chartView === "spread" && averageSpread && (
                    <span className="shrink-0 text-xs text-[var(--tg-text-secondary)] tabular-nums"
                      title={`Средний спред APR за ${averageSpread.label} — пунктирная линия на графике${averageSpread.partial ? ". История неполная, значение занижено" : ""}`}>
                      <span aria-hidden="true" className="mr-1.5 inline-block w-4 border-t border-dashed border-white/55 align-middle" />
                      ср. за {averageSpread.label}:{" "}
                      <span style={{ color: averageSpread.value > 0 ? "var(--tg-positive)" : averageSpread.value < 0 ? "var(--tg-negative)" : undefined }}>
                        {averageSpread.value > 0 ? "+" : ""}{formatPercent(averageSpread.value)}
                      </span>
                      {averageSpread.partial && "*"}
                    </span>
                  )}
                  {direction && chartView === "cumulative" && averageSpread && (
                    <span className="shrink-0 text-xs text-[var(--tg-text-secondary)] tabular-nums"
                      title={`Фандинг пары за ${averageSpread.label}: получено на Short минус заплачено на Long, % от размера позиции. Без комиссий и разницы цен${averageSpread.partial ? ". История неполная" : ""}`}>
                      итого за {averageSpread.label}:{" "}
                      <span style={{ color: averageSpread.total > 0 ? "var(--tg-positive)" : averageSpread.total < 0 ? "var(--tg-negative)" : undefined }}>
                        {averageSpread.total > 0 ? "+" : ""}{formatPercent(averageSpread.total, { minimumFractionDigits: 3, maximumFractionDigits: 3 })}
                      </span>
                      {averageSpread.partial && "*"}
                    </span>
                  )}
                  </div>
                  <div className="ml-auto flex max-w-full flex-wrap items-center justify-end gap-3">
                  <div className="max-w-full overflow-x-auto">
                    <SegmentedControl
                      ariaLabel="Период истории"
                      value={timeRange}
                      onChange={setTimeRange}
                      options={TIME_RANGES.map((range) => ({
                        value: range.value,
                        label: PERIODS.find((period) => period.days === range.days)?.label ?? range.label,
                      }))}
                    />
                  </div>
                  </div>
            </div>
                {!panelRow && historyLegs.length > 0 && (
                  <p className="mb-2 flex flex-wrap items-center gap-x-3 gap-y-1 panel-text text-[var(--tg-text-secondary)]">
                    {historyLegs.map(({ role, exchange, url, intervalHours, intervalChanges }, index) => (
                      <span key={role} className="inline-flex items-center gap-1.5 whitespace-nowrap">
                        {index > 0 && <span aria-hidden="true" className="mr-1.5 text-[var(--tg-text-tertiary)]">/</span>}
                        {/* Same role colours as the table; line colours are in the legend under the chart. */}
                        <span className="font-semibold" style={{ color: role === "Short" ? "var(--tg-negative)" : "var(--tg-positive)" }}>{role}</span>
                        <ExchangeLink exchange={exchange} url={url} />
                        {intervalHours != null && (
                          <> · <span
                            className={differentIntervals ? "text-[var(--tg-warning)]" : undefined}
                            title={differentIntervals ? "Разные интервалы выплат" : undefined}
                          >{formatNumber(intervalHours)}ч</span></>
                        )}
                        {intervalChanges && (
                          <span title={intervalChanges}>{" "}(менялся)</span>
                        )}
                      </span>
                    ))}
                  </p>
                )}
            {panelRow && intervalNotes.length > 0 && (
              <p className="mb-1 panel-caption text-[var(--tg-text-tertiary)]">
                {intervalNotes.map(({ exchange, intervalChanges }) => `Интервал ${exchange} менялся: ${intervalChanges}`).join(" · ")}
              </p>
            )}
            <div className="mt-px h-[360px] shrink-0 overflow-hidden lg:h-auto lg:min-h-[360px] lg:flex-1">
              {history.isLoading ? (
                <div className="flex items-center justify-center h-full">
                  <div className="text-center">
                    <Spinner className="w-12 h-12 mx-auto mb-4" />
                    <p style={{ color: "var(--tg-text-secondary)" }}>
                      {"Загрузка истории..."}
                    </p>
                  </div>
                </div>
              ) : (
                <HistoryPanel
                  data={chartHistory}
                  selectedExchanges={exchanges}
                  direction={direction}
                  timeRange={timeRange}
                  intervalHoursByExchange={Object.fromEntries(historyLegs
                    .filter(({ intervalHours }) => intervalHours != null)
                    .map(({ exchange, intervalHours }) => [exchange, intervalHours]))}
                  currentRates={currentRates}
                  currentUpdatedAt={historyOpportunitiesUpdatedAt || undefined}
                  view={chartView}
                  averageSpread={averageSpread}
                />
              )}
            </div>
            <HistoryAprSummary
              direction={direction}
              exchanges={exchanges}
              selectedPeriod={timeRange}
              onPeriodChange={setTimeRange}
              data={aprStats}
              isLoading={history.isLoading}
            />
          </section>
        </Panel>
        )}
      </main>
    </div>
  );
}
