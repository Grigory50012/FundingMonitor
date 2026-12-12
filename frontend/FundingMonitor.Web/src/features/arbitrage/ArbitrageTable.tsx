import { formatPercent } from "../../shared/lib/format";
import React, { useState, useMemo, useCallback, useEffect, useLayoutEffect, useRef } from "react";
import { paginateGroups } from "./arbitragePagination";
import { STORAGE_KEYS } from "../../config/storageKeys";
import { useLocalStorage } from "../../shared/hooks/useLocalStorage";
import { Spinner } from "../../shared/ui/Spinner";
import { PriceValue } from "../../shared/ui/PriceValue";
import { buildPriceFormats } from "../../shared/lib/priceFormat";
import type { PriceFormat } from "../../shared/lib/priceFormat";
import type { FundingArbitrageDto } from "../../types";
import { ExchangeLink } from "../../entities/exchange/ExchangeLink";
import { aprBreakdown, calcFundingRate, dailyFundingPercent, formatAge, formatTimeUntil, fundingEffect, atRateLimit, formatRateLimit, isSelectedPair, liquidityCaption, morePairsLabel, legMark, orientShortFirst, priceSamples, pairSignals, PRIMARY_SIGNALS, staleAge, zoneLabel, type PairSignal, type SignalTone } from "./arbitrageTableModel";

export type ArbitrageRow = FundingArbitrageDto | import("../../types/generated/api").components["schemas"]["FuturesArbitrageDto"];

interface ArbitrageTableProps {
  data: ArbitrageRow[];
  futures?: boolean;
  filtersKey?: string;
  isLoading?: boolean;
  onArbitrageClick?: (row: ArbitrageRow) => void;
  /** Last opened pair; its rows are highlighted. */
  selected?: { symbol: string; short: string; long: string } | null;
  /** One pair outside the table (the pair panel): no sorting, paging or saved scroll, lower rows. */
  standalone?: boolean;
  /** Replaces the «Символ» header, e.g. with the pair panel's back button. */
  symbolHeader?: React.ReactNode;
}

function readSavedScroll(key: string | null) {
  if (!key) return null;
  try {
    const value = Number(sessionStorage.getItem(key));
    return Number.isFinite(value) && value > 0 ? value : null;
  } catch {
    return null;
  }
}

type SortColumn = "aprSpread" | "spreadApr3d" | "priceSpreadPercent" | "symbol";
type SortDirection = "asc" | "desc" | null;

interface SortConfig {
  column: SortColumn;
  direction: SortDirection;
}

interface SymbolGroup {
  symbol: string;
  best: ArbitrageRow;
  others: ArbitrageRow[];
}

type Role = "short" | "long" | null;

type Leg = {
  exchange: string;
  /** Exchange symbol, e.g. 1000PEPE-USDT, and how many coins it stands for. */
  symbol: string;
  multiplier: number;
  url: string;
  bid: number;
  ask: number;
  role: Role;
  lastSeenOnUtc?: string | null;
  volume24hUsd?: number | null;
  openInterestUsd?: number | null;
  funding: { rate: number; intervalHours: number | null; payments: number; nextFundingTime: string;
    cap?: number | null; floor?: number | null } | null;
};

function getLeg(row: ArbitrageRow, leg: "A" | "B"): Leg {
  const exchange = leg === "A" ? row.exchangeA : row.exchangeB;
  const role: Role = row.shortExchange === exchange ? "short" : row.longExchange === exchange ? "long" : null;
  return {
    exchange,
    symbol: leg === "A" ? row.symbolA : row.symbolB,
    multiplier: leg === "A" ? row.multiplierA : row.multiplierB,
    url: leg === "A" ? row.exchangeAUrl : row.exchangeBUrl,
    bid: leg === "A" ? row.bidPriceA : row.bidPriceB,
    ask: leg === "A" ? row.askPriceA : row.askPriceB,
    role,
    lastSeenOnUtc: "lastSeenOnUtcA" in row ? (leg === "A" ? row.lastSeenOnUtcA : row.lastSeenOnUtcB) : null,
    volume24hUsd: leg === "A" ? row.volume24hUsdA : row.volume24hUsdB,
    openInterestUsd: leg === "A" ? row.openInterestUsdA : row.openInterestUsdB,
    funding: "fundingRateA" in row ? {
      rate: leg === "A" ? row.fundingRateA : row.fundingRateB,
      intervalHours: leg === "A" ? row.fundingIntervalHoursA : row.fundingIntervalHoursB,
      payments: leg === "A" ? row.paymentsA : row.paymentsB,
      nextFundingTime: leg === "A" ? row.nextFundingTimeA : row.nextFundingTimeB,
      cap: leg === "A" ? row.fundingRateCapA : row.fundingRateCapB,
      floor: leg === "A" ? row.fundingRateFloorA : row.fundingRateFloorB,
    } : null,
  };
}

const cellBorder = { borderColor: "var(--tg-border)" };
/** Between the short and long rows of one pair: barely visible, so pairs read as units. */
const innerBorder = { borderColor: "color-mix(in srgb, var(--tg-border) 35%, transparent)" };
type CellBorder = typeof cellBorder;
const DEFAULT_PRICE_FORMAT: PriceFormat = { fractionDigits: 2, compact: false };


function formatInterval(hours: number | null, paymentsPerDay: number) {
  return hours !== null && hours > 0 ? `${hours} ч · ${paymentsPerDay} вып./день` : "—";
}

function formatFundingRate(percent: number) {
  return formatPercent(percent, { minimumFractionDigits: 4, maximumFractionDigits: 4 });
}

/** Quiet "×1000" or the exchange's own ticker when it names the coin differently (1000PEPE, PUMPFUN). */
function LegMark({ leg, coin }: { leg: Leg; coin: string }) {
  const mark = legMark(leg.exchange, leg.symbol, leg.multiplier, coin);
  if (mark == null) return null;
  return (
    <span
      className="panel-caption tabular-nums max-w-full truncate cursor-help"
      style={{ color: "var(--tg-text-tertiary)" }}
      title={mark.title}
    >
      {mark.label}
    </span>
  );
}

/** Shown only when the leg's quotes stopped updating: its prices and spread may be outdated. */
function StaleMark({ leg, now }: { leg: Leg; now: number }) {
  const age = staleAge(leg.lastSeenOnUtc, now);
  if (age == null) return null;
  return (
    <span
      className="panel-caption font-semibold whitespace-nowrap"
      style={{ color: "var(--tg-warning)" }}
      title={`Данные ${leg.exchange} обновлялись ${formatAge(age)} назад: цена и спред могут быть неактуальны`}
    >
      ⚠ {formatAge(age)}
    </span>
  );
}

function ExchangeCell({ leg, coin, now, border = cellBorder }: { leg: Leg; coin: string; now: number; border?: CellBorder }) {
  return (
    <td className="px-4 py-2" style={border}>
      {/* Fixed-width group centred under the header; the badge has a fixed width so Short/Long line up. */}
      <div className="mx-auto flex w-fit items-center gap-2">
        <span
          className="w-9 shrink-0 text-left panel-text font-semibold"
          style={{ color: leg.role === "long" ? "var(--tg-positive)" : leg.role === "short" ? "var(--tg-negative)" : undefined }}
        >
          {leg.role === "long" ? "Long" : leg.role === "short" ? "Short" : "—"}
        </span>
        <ExchangeLink exchange={leg.exchange} url={leg.url} className="w-[5.5rem]" />
        {/* A fixed-width slot in every row, so marks take their own room instead of running into the
            price column, and badges stay aligned whether a row has marks or not. The exchange ticker
            and the stale warning are stacked. */}
        <span className="flex w-[3.25rem] shrink-0 flex-col items-start leading-tight">
          <LegMark leg={leg} coin={coin} />
          <StaleMark leg={leg} now={now} />
        </span>
      </div>
    </td>
  );
}

/** Entry price, with the leg's 24h volume and open interest under it; only a low volume is coloured. */
function PriceCell({ leg, format, border = cellBorder }: { leg: Leg; format: PriceFormat; border?: CellBorder }) {
  const liquidity = liquidityCaption(leg.volume24hUsd, leg.openInterestUsd);
  return (
    <td className="px-4 py-2 text-center" style={border}>
      <PriceValue value={leg.role === "short" ? leg.bid : leg.ask} format={format} className="panel-value whitespace-nowrap" />
      {liquidity && (
        <p
          className="panel-caption whitespace-nowrap"
          style={{ color: "var(--tg-text-tertiary)" }}
          title={`${leg.exchange}: объём торгов за 24 ч и открытый интерес (сумма открытых позиций)${
            liquidity.tone === "bad" ? ". Объём меньше $100K: даже небольшая позиция сдвинет цену, спред цены может быть ненастоящим"
            : liquidity.tone === "warn" ? ". Объём меньше $1M: крупную позицию сложно открыть и закрыть без сдвига цены" : ""}`}
        >
          <span style={liquidity.tone ? { color: liquidity.tone === "bad" ? "var(--tg-negative)" : "var(--tg-warning)" } : undefined}>
            {liquidity.volume}
          </span>
          {liquidity.openInterest && ` · ${liquidity.openInterest}`}
        </p>
      )}
    </td>
  );
}

/** Rate coloured by its effect on the position: green when the leg receives funding, red when it pays. */
function FundingCells({ leg, now, border = cellBorder }: { leg: Leg; now: number; border?: CellBorder }) {
  if (!leg.funding) return null;
  const percent = calcFundingRate(leg.funding.rate);
  const effect = fundingEffect(percent, leg.role);
  const color = effect == null || effect === 0 ? "var(--tg-text-tertiary)"
    : effect > 0 ? "var(--tg-positive)" : "var(--tg-negative)";
  const limit = formatRateLimit(leg.funding.cap, leg.funding.floor);
  const title = [
    effect == null || effect === 0 ? null
      : `${leg.role === "short" ? "Short" : "Long"} ${effect > 0 ? "получает" : "платит"} ${formatFundingRate(Math.abs(percent))} за выплату`,
    limit && `Лимит ставки на ${leg.exchange}: ${limit} за выплату${atRateLimit(leg.funding.rate, leg.funding.cap, leg.funding.floor) ? " — ставка у лимита" : ""}`,
  ].filter(Boolean).join("\n") || undefined;
  return (
    <>
      <td className="px-4 py-2 text-center" style={border} title={title}>
        <p className="panel-value" style={{ color }}>{formatFundingRate(percent)}</p>
        <p className="panel-caption" style={{ color: "var(--tg-text-tertiary)" }}>
          {formatInterval(leg.funding.intervalHours, leg.funding.payments)}
        </p>
      </td>
      <td className="px-4 py-2 text-center" style={border}>
        <p>{new Date(leg.funding.nextFundingTime).toLocaleTimeString([], { hour: "2-digit", minute: "2-digit" })}</p>
        <p className="panel-caption" style={{ color: "var(--tg-text-tertiary)" }}>
          {Number.isFinite(Date.parse(leg.funding.nextFundingTime)) &&
            (Date.parse(leg.funding.nextFundingTime) <= now ? "выплата сейчас"
              : `через ${formatTimeUntil(Date.parse(leg.funding.nextFundingTime) - now)}`)}
        </p>
      </td>
    </>
  );
}

function AprValue({ row }: { row: ArbitrageRow }) {
  const apr = row.aprSpread;
  const text = apr === null ? "—" : formatPercent(apr, { minimumFractionDigits: 0 });
  if ("fundingRateA" in row) return text;
  const color = apr === null || apr === 0 ? "var(--tg-text-tertiary)"
    : apr > 0 ? "var(--tg-positive)" : "var(--tg-negative)";
  return <span style={{ color }}>{text}</span>;
}

function signedPercent(value: number, digits = 2) {
  return `${value > 0 ? "+" : ""}${formatPercent(value, { minimumFractionDigits: digits, maximumFractionDigits: digits })}`;
}

/** Breakdown of the pair's APR for the tooltip; the row must be short-first. */
function aprTitle(row: FundingArbitrageDto) {
  const breakdown = aprBreakdown(
    { exchange: row.exchangeA, rate: row.fundingRateA, payments: row.paymentsA, apr: row.aprA },
    { exchange: row.exchangeB, rate: row.fundingRateB, payments: row.paymentsB, apr: row.aprB },
  );
  const leg = (role: string, value: typeof breakdown.short) =>
    `${role} ${value.exchange}: ${formatFundingRate(calcFundingRate(value.rate))} × ${value.payments} вып./день × 365 → ` +
    `${value.receives ? "получает" : "платит"} ${formatPercent(Math.abs(value.effect))} годовых`;
  return [
    leg("Short", breakdown.short),
    leg("Long", breakdown.long),
    "",
    `Итого: ${signedPercent(breakdown.total)} APR ≈ ${signedPercent(breakdown.daily, 3)} в сутки`,
    "При текущих ставках, без комиссий и спреда цены",
  ].join("\n");
}

const HISTORY_WINDOWS = [
  { key: "spreadApr1d", days: 1, label: "1д", long: "1 день" },
  { key: "spreadApr3d", days: 3, label: "3д", long: "3 дня" },
  { key: "spreadApr7d", days: 7, label: "7д", long: "7 дней" },
] as const;

/**
 * Spread APR over past payments (1/3/7 days) and how much of the last week it was
 * positive: shows whether the current APR is a trend or a one-minute spike.
 */
function HistoryApr({ row }: { row: FundingArbitrageDto }) {
  const values = HISTORY_WINDOWS.map((window) => {
    const value = row[window.key] ?? null;
    // History shorter than the window: the value covers fewer days and reads low.
    const partial = value != null && row.historyDays != null && row.historyDays < window.days - 0.05;
    return { ...window, value, partial };
  });
  const [day, threeDays, week] = values;
  if (values.every(({ value }) => value == null)) return <span style={{ color: "var(--tg-text-tertiary)" }}>—</span>;

  const color = (value: number | null) => value == null || value === 0 ? "var(--tg-text-tertiary)"
    : value > 0 ? "var(--tg-positive)" : "var(--tg-negative)";
  const short = (item: (typeof values)[number]) => item.value == null ? "—"
    : `${signedPercent(item.value, 0)}${item.partial ? "*" : ""}`;
  const title = [
    "Спред APR по прошлым выплатам (Short − Long):",
    ...values.map((item) => `${item.long}: ${item.value == null ? "нет данных" : signedPercent(item.value)}${item.partial ? "*" : ""}`),
    row.positiveShare7d != null && `В плюсе ${formatPercent(row.positiveShare7d, { minimumFractionDigits: 0, maximumFractionDigits: 0 })} времени за 7 дней`,
    values.some(({ partial }) => partial) && row.historyDays != null &&
      `* История есть только за ${formatPercent(row.historyDays, { minimumFractionDigits: 0, maximumFractionDigits: 1 }).replace("%", "")} дн. — значение неполное`,
  ].filter(Boolean).join("\n");

  return (
    <div title={title}>
      <p className="panel-value" style={{ color: color(threeDays.value), opacity: threeDays.partial ? 0.6 : 1 }}>
        {threeDays.value == null ? "—" : `${signedPercent(threeDays.value, 1)}${threeDays.partial ? "*" : ""}`}
      </p>
      <p className="panel-caption whitespace-nowrap" style={{ color: "var(--tg-text-tertiary)" }}>
        1д <span style={{ color: color(day.value) }}>{short(day)}</span>
        {" · "}7д <span style={{ color: color(week.value) }}>{short(week)}</span>
      </p>
      {row.positiveShare7d != null && (
        <p className="panel-caption whitespace-nowrap" style={{ color: "var(--tg-text-tertiary)" }}>
          в плюсе {formatPercent(row.positiveShare7d, { minimumFractionDigits: 0, maximumFractionDigits: 0 })}
        </p>
      )}
    </div>
  );
}

function DailyIncome({ row }: { row: FundingArbitrageDto }) {
  const daily = dailyFundingPercent(row.aprSpread);
  return daily == null ? "—" : formatPercent(daily, { minimumFractionDigits: 2, maximumFractionDigits: 3 });
}

function PriceSpread({ item, format }: { item: ArbitrageRow; format: PriceFormat }) {
  const percent = item.priceSpreadPercent;
  const amount = item.priceSpread;
  const sign = percent > 0 ? "+" : percent < 0 ? "-" : "";
  const color = percent > 0
    ? "var(--tg-positive)"
    : percent < 0 ? "var(--tg-negative)" : "var(--tg-text)";
  return (
    <>
      <p className="panel-value" style={{ color }}>
        {sign}{formatPercent(Math.abs(percent), { minimumFractionDigits: 4, maximumFractionDigits: 4 })}
      </p>
      <p className="panel-caption" style={{ color: "var(--tg-text-tertiary)" }}
        title={item.multiplierA > 1 || item.multiplierB > 1
          ? `Разница цен за одну монету ${item.symbol.replace(/-USDT$/, "")}` : undefined}>
        <PriceValue value={amount} format={format} showPlus />
      </p>
    </>
  );
}

/** The two table rows of one pair: Short first, then Long. */
const SIGNAL_COLORS: Record<SignalTone, string> = {
  good: "var(--tg-positive)",
  warn: "var(--tg-warning)",
  bad: "var(--tg-negative)",
};

/** Road-sign hints under the symbol: red ones make the pair harder to trade, green ones easier. */
/** Width of each primary slot: "≠", "▲", "7д+"/"18ч". */
const PRIMARY_SLOT_WIDTHS: Record<string, string> = { intervals: "1em", price: "1em", streak: "2.4em" };

function SignalMark({ signal }: { signal: PairSignal }) {
  return (
    <span className="cursor-help whitespace-nowrap" style={{ color: SIGNAL_COLORS[signal.tone] }}
      title={signal.title} aria-label={signal.title}>
      {signal.text}
    </span>
  );
}

/**
 * Road-sign hints under the symbol. Interval, price and streak signs sit in fixed slots on the
 * first line (empty slot keeps its place), the rarer ones follow on the second line in a fixed order.
 */
function PairSignals({ row }: { row: ArbitrageRow }) {
  if (!("fundingRateA" in row)) return null;
  const signals = pairSignals(row);
  if (signals.length === 0) return null;
  const byKey = new Map(signals.map((signal) => [signal.key, signal]));
  const extra = signals.filter((signal) => !PRIMARY_SIGNALS.includes(signal.key));
  return (
    <div className="mt-1 panel-caption font-semibold leading-tight">
      <p className="flex justify-center gap-x-1">
        {PRIMARY_SIGNALS.map((key) => {
          const signal = byKey.get(key);
          return (
            <span key={key} className="inline-block text-center" style={{ width: PRIMARY_SLOT_WIDTHS[key] }}>
              {signal && <SignalMark signal={signal} />}
            </span>
          );
        })}
      </p>
      {extra.length > 0 && (
        <p className="mt-0.5 flex flex-wrap justify-center gap-x-1.5">
          {extra.map((signal) => <SignalMark key={signal.key} signal={signal} />)}
        </p>
      )}
    </div>
  );
}

function PairRows({ row, symbolCell, priceFormats, now, selected, onClick, showHistoryApr = true }: {
  row: ArbitrageRow;
  /** The pair page shows history APR in its own table under the chart. */
  showHistoryApr?: boolean;
  symbolCell: React.ReactNode;
  /** By exchange symbol for leg prices, by coin for the spread of one coin. */
  priceFormats: ReadonlyMap<string, PriceFormat>;
  now: number;
  selected: boolean;
  onClick?: (row: ArbitrageRow) => void;
}) {
  const view = orientShortFirst(row);
  const title = "fundingRateA" in view ? aprTitle(view) : undefined;
  const first = getLeg(view, "A");
  const second = getLeg(view, "B");
  const format = (symbol: string) => priceFormats.get(symbol) ?? DEFAULT_PRICE_FORMAT;
  const handleClick = () => onClick?.(row);
  // One tbody per pair, so hover and selection colour both of its rows.
  return (
    <tbody
      className={`transition-colors ${selected ? "bg-[var(--tg-bg-tertiary)]" : "hover:bg-[color-mix(in_srgb,var(--tg-bg-tertiary)_50%,transparent)]"}`}
      aria-selected={selected || undefined}
    >
      <tr className="border-t cursor-pointer" onClick={handleClick} style={cellBorder}>
        <td className="px-4 py-3 text-center align-middle" rowSpan={2}
          style={selected ? { ...cellBorder, boxShadow: "inset 3px 0 0 var(--accent)" } : cellBorder}>
          {symbolCell}
          <PairSignals row={view} />
        </td>
        <ExchangeCell leg={first} coin={view.symbol} now={now} border={innerBorder} />
        <PriceCell leg={first} format={format(first.symbol)} border={innerBorder} />
        <td className="px-4 py-3 text-center align-middle" rowSpan={2} style={cellBorder}>
          <PriceSpread item={view} format={format(view.symbol)} />
        </td>
        <FundingCells leg={first} now={now} border={innerBorder} />
        {"fundingRateA" in view && (
          <td className="px-4 py-3 text-center align-middle" rowSpan={2} style={cellBorder} title={title}>
            <DailyIncome row={view} />
          </td>
        )}
        <td className="px-4 py-3 text-center panel-value align-middle" rowSpan={2} style={cellBorder} title={title}>
          <AprValue row={view} />
        </td>
        {"fundingRateA" in view && showHistoryApr && (
          <td className="px-2 py-3 text-center align-middle" rowSpan={2} style={cellBorder}>
            <HistoryApr row={view} />
          </td>
        )}
      </tr>
      <tr className="border-t cursor-pointer" onClick={handleClick} style={cellBorder}>
        <ExchangeCell leg={second} coin={view.symbol} now={now} />
        <PriceCell leg={second} format={format(second.symbol)} />
        <FundingCells leg={second} now={now} />
      </tr>
    </tbody>
  );
}

function SortIcon({ active, direction }: { active: boolean; direction: SortDirection }) {
  if (!active || !direction) {
    return (
      <svg className="w-4 h-4 text-gray-600" fill="none" stroke="currentColor" viewBox="0 0 24 24">
        <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={2} d="M7 16V4m0 0L3 8m4-4l4 4m6 0v12m0 0l4-4m-4 4l-4-4" />
      </svg>
    );
  }
  return (
    <svg className="w-4 h-4 text-[var(--accent)]" fill="none" stroke="currentColor" viewBox="0 0 24 24">
      <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={2} d={direction === "asc" ? "M5 15l7-7 7 7" : "M19 9l-7 7-7-7"} />
    </svg>
  );
}

const headerClass = "px-4 py-3 text-center font-medium border-b sticky top-0 z-20";
const headerStyle = {
  position: "sticky" as const,
  top: 0,
  backgroundColor: "var(--tg-bg-secondary)",
  color: "var(--tg-text-secondary)",
  borderColor: "var(--tg-border)",
};

export const ArbitrageTable: React.FC<ArbitrageTableProps> = ({
  data,
  futures = false,
  filtersKey = "",
  isLoading = false,
  onArbitrageClick,
  selected = null,
  standalone = false,
  symbolHeader,
}) => {
  const priceFormats = useMemo(() => buildPriceFormats(data.flatMap(priceSamples)), [data]);
  const [sortConfig, setSortConfig] = useLocalStorage<SortConfig>(
    futures ? "arbitrage.futures.tableSort" : STORAGE_KEYS.arbitrageSort,
    { column: futures ? "priceSpreadPercent" : "aprSpread", direction: "desc" },
    (value) => {
      if (!value || typeof value !== "object") return false;
      const sort = value as SortConfig;
      return ["aprSpread", "spreadApr3d", "priceSpreadPercent", "symbol"].includes(sort.column) &&
        [null, "asc", "desc"].includes(sort.direction);
    },
  );
  const [expandedSymbols, setExpandedSymbols] = useState<Set<string>>(new Set());
  const [page, setPage] = useLocalStorage(futures ? "arbitrage.futures.page" : STORAGE_KEYS.arbitragePage, 1,
    (value) => typeof value === "number" && Number.isSafeInteger(value) && value > 0);
  const [pageSize, setPageSize] = useLocalStorage(futures ? "arbitrage.futures.pageSize" : STORAGE_KEYS.arbitragePageSize, 25,
    (value) => typeof value === "number" && [25, 50, 100].includes(value));
  const [previousFiltersKey, setPreviousFiltersKey] = useState(filtersKey);
  const scrollRef = useRef<HTMLDivElement>(null);
  // Countdowns to the next payment tick on their own, also without auto-refresh.
  const [now, setNow] = useState(() => Date.now());
  useEffect(() => {
    const id = window.setInterval(() => setNow(Date.now()), 15_000);
    return () => window.clearInterval(id);
  }, []);

  // Numeric columns start with the best values on top: desc → asc → off.
  const handleSort = (column: SortColumn) => {
    if (standalone) return;
    setPage(1);
    setSortConfig((prev) => {
      const first: SortDirection = column === "symbol" ? "asc" : "desc";
      const second: SortDirection = first === "desc" ? "asc" : "desc";
      if (prev.column !== column || prev.direction === null) return { column, direction: first };
      return { column, direction: prev.direction === first ? second : null };
    });
  };

  const toggleExpand = useCallback((symbol: string) => {
    setExpandedSymbols((prev) => {
      const next = new Set(prev);
      if (next.has(symbol)) next.delete(symbol);
      else next.add(symbol);
      return next;
    });
  }, []);

  const compareRows = useCallback((a: ArbitrageRow, b: ArbitrageRow) => {
    if (!sortConfig.direction) return 0;
    const { column, direction } = sortConfig;
    const multiplier = direction === "asc" ? 1 : -1;
    if (column === "symbol") return a.symbol.localeCompare(b.symbol) * multiplier;
    const value = (row: ArbitrageRow) => column === "aprSpread" ? row.aprSpread
      : column === "spreadApr3d" ? ("spreadApr3d" in row ? row.spreadApr3d ?? null : null)
      : row.priceSpreadPercent;
    const valueA = value(a);
    const valueB = value(b);
    if (valueA === null) return valueB === null ? 0 : 1;
    if (valueB === null) return -1;
    return (valueA - valueB) * multiplier;
  }, [sortConfig]);

  // Лучший APR определяет основную пару независимо от сортировки таблицы.
  const groupedData = useMemo(() => {
    const groups = new Map<string, ArbitrageRow[]>();
    for (const item of data) {
      const existing = groups.get(item.symbol);
      if (existing) existing.push(item);
      else groups.set(item.symbol, [item]);
    }
    const result: SymbolGroup[] = [];
    for (const [symbol, items] of groups) {
      const metric = futures ? "priceSpreadPercent" : "aprSpread";
      const best = items.reduce((current, item) =>
        (item[metric] ?? -Infinity) > (current[metric] ?? -Infinity) ? item : current,
      );
      result.push({
        symbol,
        best,
        others: items.filter((item) => item !== best).sort(compareRows),
      });
    }
    return result.sort((a, b) => compareRows(a.best, b.best));
  }, [data, compareRows, futures]);

  // The pair panel shows every row it gets and leaves the table's saved page alone.
  const pagination = paginateGroups(groupedData, standalone ? 1 : page, standalone ? Math.max(groupedData.length, 1) : pageSize);
  if (standalone) {
    // Nothing to sync.
  } else if (previousFiltersKey !== filtersKey) {
    setPreviousFiltersKey(filtersKey);
    setPage(1);
  } else if (!isLoading && pagination.page !== page) {
    setPage(pagination.page);
  }

  // Scroll survives a visit to the pair page: it is saved per tab for the browser session and
  // restored once the rows are back. A new page, page size, filter or sort starts from the top.
  const scrollKey = standalone ? null : `fundingMonitor.arbitrageScroll.${futures ? "futures" : "funding"}`;
  const pendingScroll = useRef(readSavedScroll(scrollKey));
  const viewKey = `${pagination.page}|${pageSize}|${filtersKey}|${JSON.stringify(sortConfig)}`;
  const shownViewKey = useRef<string | null>(null);
  useLayoutEffect(() => {
    const element = scrollRef.current;
    if (!element || standalone) return;
    if (shownViewKey.current !== null && shownViewKey.current !== viewKey) {
      pendingScroll.current = null;
      element.scrollTop = 0;
    } else if (pendingScroll.current !== null && element.scrollHeight > element.clientHeight) {
      element.scrollTop = pendingScroll.current;
      pendingScroll.current = null;
    }
    shownViewKey.current = viewKey;
  });
  const saveScroll = (event: React.UIEvent<HTMLDivElement>) => {
    if (!scrollKey) return;
    try {
      sessionStorage.setItem(scrollKey, String(Math.round(event.currentTarget.scrollTop)));
    } catch {
      // Storage disabled: the table just opens at the top.
    }
  };

  if (isLoading) {
    return (
      <div className="flex h-full items-center justify-center" role="status">
        <div className="text-center text-[var(--tg-text-secondary)]">
          <Spinner className="mx-auto mb-4 h-12 w-12" />
          <p>Загрузка арбитражных данных...</p>
        </div>
      </div>
    );
  }

  if (groupedData.length === 0) {
    return (
      <div className="flex items-center justify-center h-full" style={{ color: "var(--tg-text-tertiary)" }}>
        <p>Нет арбитражных возможностей</p>
      </div>
    );
  }

  const ariaSort = (column: SortColumn) => standalone ? undefined : sortConfig.column === column
    ? sortConfig.direction === "desc" ? "descending" : sortConfig.direction === "asc" ? "ascending" : "none"
    : undefined;

  return (
    <div className={standalone ? "shrink-0" : "h-full flex flex-col"}>
      <div ref={scrollRef} onScroll={scrollKey ? saveScroll : undefined}
        className={standalone ? "overflow-x-auto" : "flex-1 min-h-0 overflow-auto [scrollbar-gutter:stable]"}>
        <table className={`w-full table-fixed panel-text ${standalone ? "[&_th]:px-2 [&_th]:py-1.5 [&_td]:py-1.5" : ""} border-separate border-spacing-0 ${futures ? "[&_td]:px-1 [&_th]:px-1 [&_td_div]:flex-wrap [&_th_div]:flex-wrap [&_th_button]:flex-wrap" : "min-w-[1100px]"} [&_tbody_td]:border-b [&_tbody_td]:border-[var(--tg-border)] [&_td]:break-words`}>
          <colgroup>{(futures ? [16, 29, 21, 21, 13] : standalone ? [10, 19, 12, 13, 14, 10, 10, 12] : [9, 17, 11, 12, 12, 9, 9, 10, 11]).map((width, index) => <col key={index} style={{ width: width + "%" }} />)}</colgroup>
          <thead style={{ backgroundColor: "var(--tg-bg-secondary)" }}>
            <tr>
              <th className={headerClass} style={headerStyle}>{symbolHeader ?? "Символ"}</th>
              <th className={headerClass} style={headerStyle}>Биржи</th>
              <th className={headerClass} style={headerStyle}>
                <span title="Short — bid (цена продажи), Long — ask (цена покупки)">Цена в стакане</span>
              </th>
              <th className={`${headerClass} ${standalone ? "" : "cursor-pointer"} transition-colors`} style={headerStyle}
                aria-sort={ariaSort("priceSpreadPercent")} onClick={() => handleSort("priceSpreadPercent")}>
                <div className="flex items-center justify-center gap-2">
                  <span title="Bid шорта − Ask лонга. Плюс — вход по выгодной цене">Спред цены</span>
                  {!standalone && <SortIcon active={sortConfig.column === "priceSpreadPercent"} direction={sortConfig.direction} />}
                </div>
              </th>
              {!futures && <>
                <th className={headerClass} style={headerStyle}>
                  <span title="Зелёная — позиция получает фандинг, красная — платит">Ставка финансирования</span>
                </th>
                <th className={headerClass} style={headerStyle}>
                  <span title="Время ближайшей выплаты в часовом поясе браузера">Время выплат</span>
                  <p className="panel-caption font-normal" style={{ color: "var(--tg-text-tertiary)" }}>{zoneLabel(new Date(now))}</p>
                </th>
                <th className={headerClass} style={headerStyle}>
                  <span title="Фандинг пары за сутки при текущих ставках, % от размера позиции (APR / 365). Сравним при разных интервалах выплат">
                    Доход в сутки
                  </span>
                </th>
              </>}
              <th
                scope="col"
                aria-sort={ariaSort("aprSpread")}
                className="px-4 py-3 text-center font-semibold border-b sticky top-0 z-20"
                style={{ backgroundColor: "var(--tg-bg-secondary)", borderColor: "var(--tg-border)" }}
              >
                <button type="button" className="mx-auto flex items-center gap-2" onClick={() => handleSort("aprSpread")}>
                  {futures ? "APR фандинга" : "APR"}
                  {!standalone && <SortIcon active={sortConfig.column === "aprSpread"} direction={sortConfig.direction} />}
                </button>
              </th>
              {!futures && !standalone && (
                <th
                  scope="col"
                  aria-sort={ariaSort("spreadApr3d")}
                  className={`${headerClass} px-2`}
                  style={headerStyle}
                >
                  <button type="button" className="mx-auto flex items-center gap-2" onClick={() => handleSort("spreadApr3d")}
                    title="Спред APR по прошлым выплатам за 3 дня (под ним 1 и 7 дней) и доля времени за неделю, когда спред был в плюсе. Показывает, держится ли выгода или это минутный всплеск">
                    APR 3д
                    {!standalone && <SortIcon active={sortConfig.column === "spreadApr3d"} direction={sortConfig.direction} />}
                  </button>
                </th>
              )}
            </tr>
          </thead>
          {pagination.items.map((group) => {
              const isExpanded = expandedSymbols.has(group.symbol);
              return (
                <React.Fragment key={group.symbol}>
                  <PairRows
                    row={group.best}
                    priceFormats={priceFormats}
                    now={now}
                    selected={isSelectedPair(group.best, selected)}
                    onClick={onArbitrageClick}
                    showHistoryApr={!standalone}
                    symbolCell={
                      <div className="flex flex-col items-center justify-center gap-0.5">
                        <span className="panel-value" style={{ color: "var(--tg-text)" }}>
                          {group.best.symbol.replace("-USDT", "")}
                        </span>
                        {group.others.length > 0 && (
                          <button
                            type="button"
                            onClick={(e) => {
                              e.stopPropagation();
                              toggleExpand(group.symbol);
                            }}
                            className="panel-caption rounded px-1.5 py-0.5 whitespace-nowrap text-[var(--tg-text-secondary)] hover:text-[var(--tg-text)] hover:bg-[var(--tg-bg-tertiary)]"
                            aria-expanded={isExpanded}
                            title={isExpanded ? "Скрыть другие пары этой монеты" : "Другие пары бирж для этой монеты"}
                          >
                            {isExpanded ? "скрыть" : morePairsLabel(group.others.length)}
                          </button>
                        )}
                      </div>
                    }
                  />
                  {isExpanded && group.others.map((item) => (
                    <PairRows
                      key={`${item.symbol}-${item.exchangeA}-${item.exchangeB}`}
                      row={item}
                      priceFormats={priceFormats}
                      now={now}
                      selected={isSelectedPair(item, selected)}
                      onClick={onArbitrageClick}
                      symbolCell={null}
                    />
                  ))}
                </React.Fragment>
              );
            })}
        </table>
      </div>
      {/* Quiet footer: count on the left, page size and arrows on the right; arrows only when there is more than one page. */}
      {!standalone && <nav aria-label="Страницы арбитражных возможностей" className="mt-2 flex items-center justify-between gap-3 pt-1 text-xs tabular-nums text-[var(--tg-text-tertiary)]">
        <span>{pagination.start}–{pagination.end} из {groupedData.length}</span>
        <div className="flex items-center gap-3">
          <label className="relative flex cursor-pointer items-center gap-0.5 rounded-md px-1.5 py-1 hover:bg-[var(--tg-bg-tertiary)] hover:text-[var(--tg-text-secondary)]"
            title="Монет на странице">
            <span>по {pageSize}</span>
            <svg aria-hidden="true" className="size-3" fill="none" stroke="currentColor" viewBox="0 0 24 24">
              <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={2} d="M19 9l-7 7-7-7" />
            </svg>
            {/* Native select over the label: keyboard and screen readers work as usual. */}
            <select
              aria-label="Монет на странице"
              className="absolute inset-0 cursor-pointer opacity-0"
              value={pageSize}
              onChange={(event) => { setPageSize(Number(event.target.value)); setPage(1); }}
            >
              {[25, 50, 100].map((size) => <option key={size} value={size}>{size}</option>)}
            </select>
          </label>
          {pagination.pageCount > 1 && (
            <div className="flex items-center">
              <button type="button" aria-label="Предыдущая страница" title="Предыдущая страница"
                className="flex size-6 items-center justify-center rounded-md text-base leading-none hover:bg-[var(--tg-bg-tertiary)] hover:text-[var(--tg-text)] disabled:pointer-events-none disabled:opacity-30"
                disabled={pagination.page === 1} onClick={() => setPage(pagination.page - 1)}>‹</button>
              <span className="min-w-[3.5em] text-center text-[var(--tg-text-secondary)]" aria-live="polite">
                {pagination.page} / {pagination.pageCount}
              </span>
              <button type="button" aria-label="Следующая страница" title="Следующая страница"
                className="flex size-6 items-center justify-center rounded-md text-base leading-none hover:bg-[var(--tg-bg-tertiary)] hover:text-[var(--tg-text)] disabled:pointer-events-none disabled:opacity-30"
                disabled={pagination.page === pagination.pageCount} onClick={() => setPage(pagination.page + 1)}>›</button>
            </div>
          )}
        </div>
      </nav>}
    </div>
  );
};
