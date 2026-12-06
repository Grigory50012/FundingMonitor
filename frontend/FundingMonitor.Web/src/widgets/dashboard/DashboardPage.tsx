import { filterHistoryByExchange } from "../../features/historical-rates/historyChartModel";
import { PercentFilter, RefreshControl, ResetButton } from "../../features/arbitrage/ArbitrageControls";
import { useMemo, useState } from "react";
import { FuturesPanel } from "../../features/arbitrage/FuturesPanel";
import { ArbitrageTable, type ArbitrageRow } from "../../features/arbitrage/ArbitrageTable";
import { CompactFilter } from "../../features/filters/CompactFilter";
import { HistoryAprSummary } from "../../features/historical-rates/HistoryAprSummary";
import { calculateAprStats } from "../../features/historical-rates/aprStats";
import { HistoryChartPanel as HistoryPanel, type CurrentFundingRate, type HistoryChartView } from "../../features/historical-rates/HistoryChartPanel";
import { useLocalStorage } from "../../shared/hooks/useLocalStorage";
import { STORAGE_KEYS } from "../../config/storageKeys";
import { HISTORY_ROLE_COLORS } from "../../features/historical-rates/historySeriesPresentation";
import { Panel } from "../../shared/ui/Panel";
import { Spinner } from "../../shared/ui/Spinner";
import { formatNumber, formatPercent } from "../../shared/lib/format";
import { toUsdtSymbol } from "../../shared/lib/symbols";
import { PERIODS, type ExchangeType } from "../../types";
import { TIME_RANGES } from "../../types/history";
import { EMPTY_ARBITRAGE_FILTERS, useDashboardData } from "./useDashboardData";

function getFundingLegs(row: ArbitrageRow) {
  return [
    { exchange: row.exchangeA, url: row.exchangeAUrl, intervalHours: "fundingIntervalHoursA" in row ? row.fundingIntervalHoursA : null, nextFundingTime: "nextFundingTimeA" in row ? row.nextFundingTimeA : null },
    { exchange: row.exchangeB, url: row.exchangeBUrl, intervalHours: "fundingIntervalHoursB" in row ? row.fundingIntervalHoursB : null, nextFundingTime: "nextFundingTimeB" in row ? row.nextFundingTimeB : null },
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

export function DashboardPage() {
  const [mode, setMode] = useState<"funding" | "futures">("funding");
  const [tableHovered, setTableHovered] = useState(false);
  const [futuresUpdatedAt, setFuturesUpdatedAt] = useState(0);
  const {
    mainFilters,
    setMainFilters,
    arbitrageFilters,
    setArbitrageFilters,
    arbitrageFiltersValid,
    arbitrageAutoRefresh,
    setArbitrageAutoRefresh,
    history,
    arbitrage,
    historyOpportunities,
    historyOpportunitiesUpdatedAt,
    availableCoins,
    timeRange,
    setTimeRange,
    errorMessage,
  } = useDashboardData(mode === "funding", tableHovered);
  const [chartView, setChartView] = useLocalStorage<HistoryChartView>(
    STORAGE_KEYS.historyViewMode,
    "spread",
    (value) => value === "spread" || value === "cumulative" || value === "exchanges",
  );

  function selectOpportunity(row: ArbitrageRow) {
    setMainFilters({
      symbol: row.symbol.replace(/-USDT$/, ""),
      exchanges: [row.exchangeA, row.exchangeB] as ExchangeType[],
      direction: row.shortExchange && row.longExchange
        ? { short: row.shortExchange, long: row.longExchange }
        : null,
      fundingLegs: getFundingLegs(row),
    });
  }

  const chartHistory = useMemo(() => filterHistoryByExchange(history.data, mainFilters.exchanges),
    [history.data, mainFilters.exchanges]);

  // APR is computed from the same history as the chart, over rolling windows.
  // Recomputed when the history changes and once a minute as the windows slide.
  const aprMinute = Math.floor(Date.now() / 60_000);
  const aprStats = useMemo(() => calculateAprStats(chartHistory, PERIODS, aprMinute * 60_000),
    [chartHistory, aprMinute]);

  const direction = mainFilters.direction;
  const historySymbol = toUsdtSymbol(mainFilters.symbol).toUpperCase();
  const selectedRow = direction && historyOpportunities.find((row) =>
    sameName(row.symbol, historySymbol) &&
    sameName(row.shortExchange, direction.short) &&
    sameName(row.longExchange, direction.long),
  );
  const liveLegs = selectedRow ? getFundingLegs(selectedRow) : [];
  const periodDays = TIME_RANGES.find((range) => range.value === timeRange)?.days ?? 1;
  const now = Date.now();
  const periodStart = now - periodDays * 86_400_000;
  const historyLegs = direction ? [
    { role: "Short", exchange: direction.short },
    { role: "Long", exchange: direction.long },
  ].map((leg) => {
    const live = liveLegs.find(({ exchange }) => sameName(exchange, leg.exchange));
    const saved = mainFilters.fundingLegs?.find(({ exchange }) => sameName(exchange, leg.exchange));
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
      url: live?.url || saved?.url || getFallbackTradeUrl(leg.exchange, historySymbol),
      intervalHours: currentMinutes != null ? currentMinutes / 60 : undefined,
      intervalChanges: changes.join("; "),
    };
  }) : [];
  // Live rate per exchange: the rate of an exchange is the same in every pair, so
  // any row of the selected coin that contains it will do (even if the pair's
  // direction flipped or it is filtered out of the main table).
  const currentRates: CurrentFundingRate[] = mainFilters.exchanges.flatMap((exchange) => {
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

  return (
    <div
      className="min-h-screen text-[var(--tg-text)]"
      style={{ backgroundColor: "var(--tg-bg)" }}
    >
      <main className="max-w-[1920px] mx-auto p-3">
        {errorMessage && (
          <div
            className="mb-6 p-4 rounded-xl"
            style={{
              backgroundColor: "rgba(229, 57, 53, 0.15)",
              border: "1px solid rgba(229, 57, 53, 0.3)",
              color: "var(--tg-negative)",
            }}
          >
            {errorMessage}
          </div>
        )}

        <Panel className="flex flex-col">
        <div className="grid lg:h-[calc(100vh-180px)] lg:min-h-[600px]">
          <section aria-labelledby="history-title" className="p-4 flex flex-col min-w-0 min-h-[420px] lg:min-h-0">
            <div className="flex min-h-8 flex-wrap items-center justify-between gap-2 mb-px">
              <div className="min-w-0">
                <h3 id="history-title" className="panel-title">
                  История ставок финансирования — {mainFilters.symbol}
                </h3>
                {historyLegs.length > 0 && (
                  <p className="text-[13px] text-[var(--tg-text-secondary)]">
                    {historyLegs.map(({ role, exchange, url, intervalHours, intervalChanges }, index) => (
                      <span key={role} className="inline-block whitespace-nowrap">
                        {index > 0 && <span className="mx-2">/</span>}
                        <span style={{ color: role === "Short" ? HISTORY_ROLE_COLORS.short : HISTORY_ROLE_COLORS.long }}>{role}</span>{" "}
                        {url ? (
                          <a href={url} target="_blank" rel="noopener noreferrer" className="hover:underline">
                            {exchange} <span aria-hidden="true">↗</span>
                          </a>
                        ) : exchange}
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
              </div>
                  <div className="ml-auto flex max-w-full flex-wrap items-center justify-end gap-3">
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
                  {direction && (
                    <div className="flex shrink-0 rounded-md p-0.5" style={{ backgroundColor: "var(--tg-bg-tertiary)" }} role="group" aria-label="Вид графика">
                      {([
                        ["spread", "Спред", "Спред APR: Short − Long"],
                        ["cumulative", "Накоплено", "Сколько пара заработала на фандинге с начала периода, % от размера позиции (без комиссий)"],
                        ["exchanges", "Биржи", "Ставки каждой биржи"],
                      ] as const).map(([value, label, title]) => (
                        <button
                          key={value}
                          type="button"
                          onClick={() => setChartView(value)}
                          aria-pressed={chartView === value}
                          title={title}
                          className="rounded px-2 py-0.5 text-xs font-medium whitespace-nowrap transition-colors"
                          style={{
                            backgroundColor: chartView === value ? "var(--tg-bg-secondary)" : "transparent",
                            color: chartView === value ? "var(--tg-text)" : "var(--tg-text-secondary)",
                          }}
                        >
                          {label}
                        </button>
                      ))}
                    </div>
                  )}
                  <div className="flex max-w-full flex-nowrap items-center gap-1 overflow-x-auto" role="group" aria-label="Период истории">
                    {TIME_RANGES.map((range) => (
                      <button
                        key={range.value}
                        type="button"
                        onClick={() => setTimeRange(range.value)}
                        aria-pressed={timeRange === range.value}
                        className="shrink-0 px-2 py-1 rounded-md text-xs font-medium whitespace-nowrap transition-all"
                        style={{
                          backgroundColor: timeRange === range.value ? "var(--tg-button)" : "var(--tg-bg-tertiary)",
                          color: timeRange === range.value ? "var(--tg-button-text)" : "var(--tg-text-secondary)",
                        }}
                      >
                        {PERIODS.find((period) => period.days === range.days)?.label ?? range.label}
                      </button>
                    ))}
                  </div>
                  </div>
            </div>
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
                  selectedExchanges={mainFilters.exchanges}
                  direction={mainFilters.direction ?? null}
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
              direction={mainFilters.direction ?? null}
              exchanges={mainFilters.exchanges}
              selectedPeriod={timeRange}
              onPeriodChange={setTimeRange}
              data={aprStats}
              isLoading={history.isLoading}
            />
          </section>
        </div>
        </Panel>

        {/* Fits the screen, so the table scrolls inside a fully visible panel instead of competing with the page scroll. */}
        <Panel className="relative mt-3 p-6 flex flex-col h-[clamp(480px,calc(100dvh-1.5rem),900px)]">
          <div className="mb-3 flex flex-wrap items-center justify-between gap-3">
            <div className="flex items-center gap-3">
              <h2 className="panel-title text-base font-semibold text-[var(--tg-text)]">Арбитраж</h2>
  <div className="flex rounded-lg border border-[var(--tg-border)] p-0.5" role="tablist" aria-label="Вид арбитража">
            {(["funding", "futures"] as const).map(value => (
              <button key={value} type="button" role="tab" id={"tab-" + value} aria-controls="arbitrage-results" aria-selected={mode === value}
                tabIndex={mode === value ? 0 : -1}
                onKeyDown={event => {
                  if (!["ArrowLeft", "ArrowRight", "Home", "End"].includes(event.key)) return;
                  event.preventDefault();
                  const next = event.key === "Home" ? "funding" : event.key === "End" ? "futures" : mode === "funding" ? "futures" : "funding";
                  setMode(next);
                  document.getElementById("tab-" + next)?.focus();
                }}
                className="rounded-md px-3 py-1 text-sm text-[var(--tg-text-secondary)] transition-colors hover:text-[var(--tg-text)] aria-selected:bg-[var(--tg-button)] aria-selected:text-[var(--tg-button-text)]"
                onClick={() => setMode(value)}>
                {value === "funding" ? "Фандинг" : "Фьючерсы"}
              </button>
            ))}
          </div>
            </div>
            <div className="flex items-center gap-3">
              <RefreshControl
                updatedAt={mode === "funding" ? arbitrage.updatedAt : futuresUpdatedAt}
                autoRefresh={arbitrageAutoRefresh}
                setAutoRefresh={setArbitrageAutoRefresh}
                paused={tableHovered}
              />
              {/* The legend describes the funding table. */}
              {mode === "funding" && (
              <div className="group relative">
                <button
                  type="button"
                  aria-label="Пояснения к таблице арбитража"
                  aria-describedby="arbitrage-table-help"
                  className="flex size-5 items-center justify-center rounded-full border border-[var(--tg-border)] text-xs font-semibold text-[var(--tg-text-secondary)] hover:text-[var(--tg-text)] focus-visible:outline focus-visible:outline-[var(--tg-button)]"
                >
                  ?
                </button>
                <div
                  id="arbitrage-table-help"
                  role="tooltip"
                  className="pointer-events-none absolute top-full right-0 z-[60] w-[46rem] max-w-[calc(100vw-4rem)] pt-1 opacity-0 transition-opacity group-hover:pointer-events-auto group-hover:opacity-100 group-focus-within:pointer-events-auto group-focus-within:opacity-100"
                >
                  <div className="grid max-h-[75vh] gap-x-5 overflow-y-auto rounded-xl border border-[var(--tg-border)] bg-[var(--tg-bg-secondary)] p-3 panel-text leading-snug text-[var(--tg-text)] shadow-lg md:grid-cols-2">
                    <div className="space-y-1">
                    <p className="font-semibold">Колонки</p>
                    <p><strong className="text-[var(--tg-negative)]">Short</strong> / <strong className="text-[var(--tg-positive)]">Long</strong> — на какой бирже открывать шорт и лонг. Short — биржа с более высоким APR.</p>
                    <p><strong>Цена в стакане</strong> — цена входа: bid для Short (продаём), ask для Long (покупаем).</p>
                    <p><strong>Спред цены</strong> — bid Short − ask Long в процентах и долларах. Плюс — вход по выгодной цене.</p>
                    <p><strong>Ставка финансирования</strong> — ставка за одну выплату: <span className="text-[var(--tg-positive)]">зелёная</span> — нога получает, <span className="text-[var(--tg-negative)]">красная</span> — платит. Под ней интервал и число выплат в день.</p>
                    <p><strong>Время выплат</strong> — ближайшая выплата в часовом поясе браузера и сколько до неё осталось.</p>
                    <p><strong>Доход в сутки</strong> — фандинг пары за сутки при текущих ставках (APR / 365).</p>
                    <p><strong>APR</strong> — годовая доходность пары по текущим ставкам: APR Short − APR Long с учётом частоты выплат.</p>
                    <p><strong>APR 3д</strong> — тот же спред по фактическим выплатам за 3 дня, под ним за 1 и 7 дней и доля недели в плюсе. * — истории меньше окна, значение неполное.</p>
                    </div>
                    <div className="space-y-1 max-md:pt-2">
                    <p className="font-semibold">Знаки под символом</p>
                    <p><span className="text-[var(--tg-positive)]">=</span> / <span className="text-[var(--tg-negative)]">≠</span> — одинаковые / разные интервалы выплат</p>
                    <p><span className="text-[var(--tg-positive)]">▲</span> / <span className="text-[var(--tg-negative)]">▼</span> — спред цены в плюс / в минус</p>
                    <p><span className="text-[var(--tg-negative)]">◷2д</span> — сколько дней фандинга съедает минус по цене</p>
                    <p><span className="text-[var(--tg-positive)]">5д</span> — дней подряд спред по выплатам в плюсе (<span className="text-[var(--tg-warning)]">1–3</span>, <span className="text-[var(--tg-negative)]">18ч</span> — меньше суток, <span className="text-[var(--tg-negative)]">0д</span> — сейчас в минусе)</p>
                    <p><span className="text-[var(--tg-negative)]">ϟ</span> — всплеск: APR сейчас намного выше, чем за 3 дня</p>
                    <p><span className="text-[var(--tg-positive)]">⇄</span> — обе ноги получают фандинг</p>
                    <p><span className="text-[var(--tg-negative)]">NEW</span> — истории меньше 3 дней</p>
                    <p><strong>+2 пары</strong> — у монеты есть другие связки бирж, нажмите, чтобы раскрыть.</p>
                    <p className="pt-1 font-semibold">Прочее</p>
                    <p><span className="text-[var(--tg-warning)]">⚠ 1 мин</span> у биржи — её данные давно не обновлялись, цене и спреду нельзя доверять.</p>
                    <p>Синяя полоса слева — пара, открытая в графике истории. Клик по строке открывает пару.</p>
                    <p>Пока курсор над таблицей, автообновление на паузе, чтобы строки не перескакивали.</p>
                    </div>
                  </div>
                </div>
              </div>
              )}
            </div>
          </div>
          <div role="tabpanel" id="arbitrage-results" aria-labelledby={"tab-" + mode} className="flex min-h-0 flex-1 flex-col">
          {mode === "futures" ? <FuturesPanel availableSymbols={availableCoins} autoRefresh={arbitrageAutoRefresh && !tableHovered}
            onSelect={selectOpportunity} onUpdatedAt={setFuturesUpdatedAt} onHoverChange={setTableHovered} /> : <>
          <div className="mb-4 flex flex-wrap items-start gap-2 text-xs">
            <CompactFilter
              selectedExchanges={arbitrageFilters.exchanges}
              onExchangesChange={(exchanges) =>
                setArbitrageFilters({ ...arbitrageFilters, exchanges })
              }
              selectedSymbol={arbitrageFilters.symbol}
              onSymbolChange={(symbol) =>
                setArbitrageFilters({ ...arbitrageFilters, symbol })
              }
              availableSymbols={availableCoins}
            />
            {([
              ["minAprPercent", "Минимальный APR пары, %", "Мин. APR, %"],
              ["maxAdversePriceSpreadPercent", "Макс. неблагоприятный спред цены, %", "Макс. спред цены, %"],
            ] as const).map(([field, label, placeholder]) => (
              <PercentFilter key={field} field={field} label={label} placeholder={placeholder} compact={field === "minAprPercent"} value={arbitrageFilters[field]}
                onChange={value => setArbitrageFilters({ ...arbitrageFilters, [field]: value })} />
            ))}
            <label
              className="dashboard-control relative cursor-pointer"
              title="Только одинаковые интервалы начисления"
            >
              <input
                className="peer sr-only"
                type="checkbox"
                role="switch"
                checked={arbitrageFilters.sameFundingIntervalOnly}
                onChange={(event) => setArbitrageFilters({
                  ...arbitrageFilters,
                  sameFundingIntervalOnly: event.target.checked,
                })}
              />
              <span aria-hidden="true" className="flex h-4 w-7 shrink-0 items-center rounded-full bg-[var(--tg-hint)] p-0.5 transition-colors peer-checked:bg-[var(--tg-button)] peer-checked:[&>span]:translate-x-3">
                <span className="size-3 rounded-full bg-white transition-transform" />
              </span>
              <span>Равные интервалы</span>
            </label>
            <ResetButton
              visible={JSON.stringify(arbitrageFilters) !== JSON.stringify(EMPTY_ARBITRAGE_FILTERS)}
              onReset={() => setArbitrageFilters(EMPTY_ARBITRAGE_FILTERS)}
            />
          </div>
          <div className="flex-1 min-h-0" hidden={!arbitrageFiltersValid}
            onMouseEnter={() => setTableHovered(true)} onMouseLeave={() => setTableHovered(false)}>
              <ArbitrageTable
                data={arbitrage.data}
                filtersKey={arbitrage.filtersKey}
                isLoading={arbitrage.isLoading}
                onArbitrageClick={selectOpportunity}
                selected={direction && mainFilters.symbol ? { symbol: mainFilters.symbol, ...direction } : null}
              />
          </div>
          </>}
          </div>
        </Panel>
      </main>
    </div>
  );
}
