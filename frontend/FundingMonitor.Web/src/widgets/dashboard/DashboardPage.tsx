import { PercentFilter, RefreshControl, ResetButton } from "../../features/arbitrage/ArbitrageControls";
import { SegmentedControl } from "../../shared/ui/SegmentedControl";
import { useState } from "react";
import { useNavigate, useSearchParams } from "react-router";
import { FuturesPanel } from "../../features/arbitrage/FuturesPanel";
import { ArbitrageTable, type ArbitrageRow } from "../../features/arbitrage/ArbitrageTable";
import { CompactFilter } from "../../features/filters/CompactFilter";
import { Panel } from "../../shared/ui/Panel";
import { STORAGE_KEYS } from "../../config/storageKeys";
import { pairPath, parseTab, type PairRouteState, type PairTab } from "../pair-analysis/pairRoute";
import { EMPTY_ARBITRAGE_FILTERS, useDashboardData } from "./useDashboardData";

type LastPair = { symbol: string; short: string; long: string };

function readLastPair(): LastPair | null {
  try {
    const value: unknown = JSON.parse(sessionStorage.getItem(STORAGE_KEYS.lastPair) ?? "null");
    if (!value || typeof value !== "object") return null;
    const pair = value as Record<string, unknown>;
    return typeof pair.symbol === "string" && typeof pair.short === "string" && typeof pair.long === "string"
      ? { symbol: pair.symbol, short: pair.short, long: pair.long } : null;
  } catch {
    return null;
  }
}

/** Main page: the arbitrage table; a row opens the pair analysis page. */
export function DashboardPage() {
  const [searchParams, setSearchParams] = useSearchParams();
  const mode = parseTab(searchParams.get("tab"));
  const setMode = (tab: PairTab) => setSearchParams(tab === "futures" ? { tab } : {}, { replace: true });
  const navigate = useNavigate();
  const [tableHovered, setTableHovered] = useState(false);
  const [futuresUpdatedAt, setFuturesUpdatedAt] = useState(0);
  const {
    arbitrageFilters,
    setArbitrageFilters,
    arbitrageFiltersValid,
    arbitrageAutoRefresh,
    setArbitrageAutoRefresh,
    arbitrage,
    availableCoins,
    errorMessage,
  } = useDashboardData(mode === "funding", tableHovered);
  const [lastPair] = useState(readLastPair);

  function openPair(row: ArbitrageRow) {
    const state: PairRouteState = {
      short: row.shortExchange,
      long: row.longExchange,
      legs: [
        { exchange: row.exchangeA, symbol: row.symbolA, url: row.exchangeAUrl, intervalHours: "fundingIntervalHoursA" in row ? row.fundingIntervalHoursA : null },
        { exchange: row.exchangeB, symbol: row.symbolB, url: row.exchangeBUrl, intervalHours: "fundingIntervalHoursB" in row ? row.fundingIntervalHoursB : null },
      ],
    };
    try {
      sessionStorage.setItem(STORAGE_KEYS.lastPair, JSON.stringify({ symbol: row.symbol, short: row.shortExchange, long: row.longExchange }));
    } catch {
      // Storage disabled: the row is just not highlighted on return.
    }
    navigate(pairPath(row, mode), { state });
  }

  return (
    <div
      className="min-h-screen text-[var(--tg-text)]"
      style={{ backgroundColor: "var(--tg-bg)" }}
    >
      <main className="max-w-[1920px] mx-auto p-1.5">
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

        {/* Fits the screen, so the table scrolls inside a fully visible panel instead of competing with the page scroll. */}
        <Panel className="relative p-3 flex flex-col h-[clamp(480px,calc(100dvh-0.75rem),1400px)]">
          <div className="mb-3 flex flex-wrap items-center justify-between gap-3">
            <div className="flex items-center gap-3">
              <h2 className="panel-title">Арбитраж</h2>
  <SegmentedControl
                ariaLabel="Вид арбитража"
                value={mode}
                onChange={setMode}
                tabs={{ idPrefix: "tab", controls: "arbitrage-results" }}
                options={[{ value: "funding", label: "Фандинг" }, { value: "futures", label: "Фьючерсы" }]}
              />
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
                  className="icon-button font-semibold"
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
                    <p><strong>Цена в стакане</strong> — цена входа: bid для Short (продаём), ask для Long (покупаем). Под ней объём торгов за 24 ч и открытый интерес (OI) на бирже; <span className="text-[var(--tg-warning)]">оранжевый объём</span> — меньше $1M, войти крупно сложно; <span className="text-[var(--tg-negative)]">красный</span> — меньше $100K, даже небольшая позиция сдвинет цену.</p>
                    <p><strong>Спред цены</strong> — bid Short − ask Long в процентах и долларах. Плюс — вход по выгодной цене. Если биржа торгует монету пачкой («×1000» у бейджа, например 1000PEPE), её цена в стакане — за 1000 монет, а спред считается за одну. Тикер у бейджа (например, PUMPFUN) — монета называется на этой бирже иначе.</p>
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
                    <p><span className="text-[var(--tg-positive)]">MAX</span> / <span className="text-[var(--tg-negative)]">MAX</span> — ставка у лимита биржи: получающая / платящая нога; <span className="text-[var(--tg-warning)]">MAX</span> — обе ставки у лимитов, спред зажат. Лимит виден в подсказке ставки</p>
                    <p><span className="text-[var(--tg-positive)]">⇄</span> — обе ноги получают фандинг</p>
                    <p><span className="text-[var(--tg-negative)]">NEW</span> — истории меньше 3 дней</p>
                    <p><strong>+2 пары</strong> — у монеты есть другие связки бирж, нажмите, чтобы раскрыть.</p>
                    <p className="pt-1 font-semibold">Прочее</p>
                    <p><span className="text-[var(--tg-warning)]">⚠ 1 мин</span> у биржи — её данные давно не обновлялись, цене и спреду нельзя доверять.</p>
                    <p>Клик по строке открывает анализ пары: графики и историю выплат. Синяя полоса слева — последняя открытая пара.</p>
                    <p>Пока курсор над таблицей, автообновление на паузе, чтобы строки не перескакивали.</p>
                    <p>Пары с APR 0% (одинаковые ставки) не показываются: они ничего не зарабатывают.</p>
                    </div>
                  </div>
                </div>
              </div>
              )}
            </div>
          </div>
          <div role="tabpanel" id="arbitrage-results" aria-labelledby={"tab-" + mode} className="flex min-h-0 flex-1 flex-col">
          {mode === "futures" ? <FuturesPanel availableSymbols={availableCoins} autoRefresh={arbitrageAutoRefresh && !tableHovered}
            onSelect={openPair} selected={lastPair} onUpdatedAt={setFuturesUpdatedAt} onHoverChange={setTableHovered} /> : <>
          <div className="mb-4 flex flex-wrap items-center gap-2 text-xs">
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
              ["minAprPercent", "Минимальный APR пары, %", "APR от"],
              ["maxAdversePriceSpreadPercent", "Максимальный неблагоприятный спред цены, %", "Потеря на цене до"],
            ] as const).map(([field, label, prefix]) => (
              <PercentFilter key={field} field={field} label={label} prefix={prefix} value={arbitrageFilters[field]}
                onChange={value => setArbitrageFilters({ ...arbitrageFilters, [field]: value })} />
            ))}
            <PercentFilter field="minVolume24hUsd" label="Минимальный объём торгов за 24 ч на каждой из двух бирж, $ (например 500K или 1M)"
              prefix="Объём от" unit="$" value={arbitrageFilters.minVolume24hUsd}
              onChange={value => setArbitrageFilters({ ...arbitrageFilters, minVolume24hUsd: value })} />
            <button
              type="button"
              className="dashboard-control"
              aria-pressed={arbitrageFilters.sameFundingIntervalOnly}
              title="Только пары с одинаковыми интервалами выплат"
              onClick={() => setArbitrageFilters({
                ...arbitrageFilters,
                sameFundingIntervalOnly: !arbitrageFilters.sameFundingIntervalOnly,
              })}
            >
              = Равные интервалы
            </button>
            <ResetButton
              filters={arbitrageFilters}
              defaults={EMPTY_ARBITRAGE_FILTERS}
              onReset={() => setArbitrageFilters(EMPTY_ARBITRAGE_FILTERS)}
            />
          </div>
          <div className="flex-1 min-h-0" hidden={!arbitrageFiltersValid}
            onMouseEnter={() => setTableHovered(true)} onMouseLeave={() => setTableHovered(false)}>
              <ArbitrageTable
                data={arbitrage.data}
                filtersKey={arbitrage.filtersKey}
                isLoading={arbitrage.isLoading}
                onArbitrageClick={openPair}
                selected={lastPair}
              />
          </div>
          </>}
          </div>
        </Panel>
      </main>
    </div>
  );
}
