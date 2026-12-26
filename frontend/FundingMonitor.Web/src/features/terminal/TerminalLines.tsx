import type { ReactNode } from "react";
import { coinOf } from "../../entities/coin/model";
import { formatNumber } from "../../shared/lib/format";
import { money, moneyTone, signedMoney } from "../../shared/lib/money";
import { roleColor } from "../../shared/lib/roleColor";
import { Row } from "./TerminalLayout";
import { formatLevel, formatPayback, formatPayments, paybackText, parseAmount, signedShare, type BookLevel, type CalculatorLeg, type OrderBook, type Payback, type PaymentPayback, type ProtectionPair } from "./terminalModel";

/** Slippage above this share is shown as a warning. */
const SLIPPAGE_WARNING = 0.001;
const BOOK_ROWS = 5;
const compact = new Intl.NumberFormat("ru-RU", { notation: "compact", maximumFractionDigits: 1 });
const time = new Intl.DateTimeFormat("ru", { hour: "2-digit", minute: "2-digit" });
const percent = (share: number) => `${formatNumber(share * 100, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}%`;
const isAmountInvalid = (value: string) => value.trim() !== "" && parseAmount(value) === undefined && value.trim() !== "0";

export function Field({ label, title, value, onChange, unit, width, className = "", isInvalid = isAmountInvalid }: {
  label: string; title: string; value: string; onChange: (value: string) => void; unit: string; width: string; className?: string;
  isInvalid?: (value: string) => boolean;
}) {
  const invalid = isInvalid(value);
  return (
    <label className={`dashboard-control cursor-text justify-between gap-1 ${className}`} title={title} data-invalid={invalid}>
      <span className="text-[var(--tg-text-secondary)]">{label}</span>
      <span className="flex items-center gap-1">
        <input className="h-full min-w-0 bg-transparent text-right tabular-nums outline-none" style={{ width }}
          inputMode="decimal" value={value} aria-label={title} aria-invalid={invalid}
          onChange={(event) => onChange(event.target.value)} />
        <span className="opacity-70">{unit}</span>
      </span>
    </label>
  );
}

/** Two overlapping coins for the size unit switch; the text stays for screen readers. */
export function CoinsIcon() {
  return (
    <>
      <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
        {/* Front coin with an inner rim, the back coin peeking out below right. */}
        <circle cx="9" cy="9" r="6.5" />
        <circle cx="9" cy="9" r="3" />
        <path d="M17.6 10.2a6.5 6.5 0 1 1-7.4 7.4" />
      </svg>
      <span className="sr-only">Монеты</span>
    </>
  );
}

/** Quiet expand/collapse link for optional details. */
export function Toggle({ open, onToggle, children }: { open: boolean; onToggle: () => void; children: ReactNode }) {
  return (
    <button type="button" className="mt-1 text-[11px] text-[var(--tg-text-secondary)] hover:text-[var(--tg-text)]"
      aria-expanded={open} onClick={onToggle}>
      {children} {open ? "▴" : "▾"}
    </button>
  );
}

function schedule(hours: number | null) {
  return hours == null ? "" : hours === 1 ? "каждый час" : `раз в ${formatNumber(hours)} ч`;
}

/** Next payment of one leg: when, how often and how much, at the current rate on the leg's own notional. */
export function PaymentLine({ leg, now }: { leg: CalculatorLeg; now: number }) {
  const at = leg.nextFundingTime!;
  const daily = leg.dailyUsd == null ? "" : `; ${formatNumber(24 / leg.intervalHours!)} выпл. в сутки — ${signedMoney(leg.dailyUsd)}`;
  return (
    <Row label={`Выплата ${leg.exchange}`}
      title={`${leg.role}: по текущей ставке на ${money(leg.notionalUsd)}, через ${formatPayback(Math.max(0, (at - now) / 3_600_000))}${daily}`}>
      <span className="text-[var(--tg-text-secondary)]">{time.format(at)}{leg.intervalHours != null && ` · ${schedule(leg.intervalHours)}`} </span>
      <span style={{ color: moneyTone(leg.nextPaymentUsd) }}>{signedMoney(leg.nextPaymentUsd)}</span>
    </Row>
  );
}

export function LegLine({ leg }: { leg: CalculatorLeg }) {
  const unit = coinOf(leg.symbol);
  const fill = leg.entryFill;
  return (
    <div>
      <Row label={`${leg.role} ${leg.exchange}`}
        title={`Количество в единицах контракта биржи${leg.multiplier !== 1 ? ` (${unit} — пачка по ${formatNumber(leg.multiplier)} монет)` : ""}, вход по ${leg.role === "Short" ? "bid" : "ask"}`}>
        <span style={{ color: roleColor(leg.role) }}>
          {formatNumber(leg.quantity, { maximumFractionDigits: leg.quantity < 10 ? 4 : 0 })} {unit}
        </span>
      </Row>
      {fill && (fill.enough && leg.exitFill?.enough !== false ? (
        <div className="flex justify-between gap-3 pb-0.5 text-[11px] tabular-nums text-[var(--tg-text-tertiary)]"
          title={`Средняя цена исполнения на этот размер по стакану ${leg.exchange} (${fill.levelsUsed} ур.) и насколько она хуже лучшей ${leg.role === "Short" ? "bid" : "ask"} ${formatLevel(fill.bestPrice)}`}>
          <span>исполнение по {formatLevel(fill.averagePrice)}</span>
          <span style={{ color: fill.slippage > SLIPPAGE_WARNING ? "var(--tg-warning)" : undefined }}>
            {fill.slippage > 0 ? `−${percent(fill.slippage)}` : "без проскальзывания"}
          </span>
        </div>
      ) : (
        <div className="truncate pb-0.5 text-[11px] tabular-nums" style={{ color: "var(--tg-warning)" }}
          title={`Стакан ${leg.exchange} не покрывает размер ноги: проскальзывание посчитано только по той части, что в нём есть, поэтому затраты больше показанных. На входе ${leg.role === "Short" ? "шорт продаёт в bid" : "лонг покупает из ask"}, на выходе — обратная сторона`}>
          стакана хватает на {fill.enough ? "вход, выход — " : ""}{money(fill.enough ? leg.exitFill!.availableUsd : fill.availableUsd)}
          {!fill.enough && leg.exitFill && !leg.exitFill.enough && ` · выход ${money(leg.exitFill.availableUsd)}`}
        </div>
      ))}
    </div>
  );
}

function BookSide({ levels, used, color }: { levels: BookLevel[]; used: number; color: string }) {
  return levels.map((level, index) => (
    <div key={`${level.price}`} className="flex justify-between gap-2 rounded px-1"
      style={{ background: index < used ? "var(--tg-bg-tertiary)" : undefined }}>
      <span style={{ color }}>{formatLevel(level.price)}</span>
      <span className="text-[var(--tg-text-secondary)]">{compact.format(level.quantity)}</span>
    </div>
  ));
}

/** Five levels of the side the leg enters into: bids for the short, asks for the long; the levels the size reaches into are highlighted. */
export function BookView({ leg, book }: { leg: CalculatorLeg; book: OrderBook }) {
  const short = leg.role === "Short";
  return (
    <div className="min-w-0 flex-1 text-[11px] tabular-nums">
      <div className="mb-0.5 px-1 text-[var(--tg-text-secondary)]"
        title={short ? "Шорт продаёт в bids — лучшие цены сверху" : "Лонг покупает из asks — лучшие цены сверху"}>
        {leg.exchange} · {short ? "bid" : "ask"}
      </div>
      <BookSide levels={(short ? book.bids : book.asks).slice(0, BOOK_ROWS)} used={leg.entryFill?.levelsUsed ?? 0}
        color={short ? "var(--tg-positive)" : "var(--tg-negative)"} />
    </div>
  );
}

export function PairLine({ label, pair }: { label: string; pair: ProtectionPair }) {
  return (
    <div className="py-px">
      <div className="flex items-baseline justify-between gap-3">
        <span className="text-[var(--tg-text-secondary)]">{label}</span>
        <span className="tabular-nums text-[var(--tg-text-secondary)]">{signedShare(pair.move)}</span>
      </div>
      <div className="flex items-baseline justify-between gap-3 tabular-nums"
        title={`SL ${pair.stop.role} ${pair.stop.exchange} срабатывает первым, затем TP ${pair.takeProfit.role} ${pair.takeProfit.exchange} закрывает вторую ногу. Триггер — по цене маркировки (Mark)`}>
        <span>SL <span style={{ color: roleColor(pair.stop.role) }}>{pair.stop.exchange}</span> {formatLevel(pair.stop.price)}</span>
        <span>TP <span style={{ color: roleColor(pair.takeProfit.role) }}>{pair.takeProfit.exchange}</span> {formatLevel(pair.takeProfit.price)}</span>
      </div>
    </div>
  );
}

/**
 * Payback in funding payments, which holds still while the costs move with the books; by the daily
 * income when a leg has no payment schedule.
 */
export function PaybackValue({ payback, fallback, now }: { payback: PaymentPayback | null | undefined; fallback: Payback; now: number }) {
  if (payback === undefined) return <span className="font-semibold">{paybackText(fallback)}</span>;
  if (payback === null) return <span className="font-semibold">—</span>;
  if (payback.payments === 0) return <span className="font-semibold">сразу</span>;
  return (
    <>
      <span className="font-semibold">{formatPayments(payback.payments)}</span>
      <span className="text-[var(--tg-text-secondary)]"> · {formatPayback((payback.at - now) / 3_600_000)}</span>
    </>
  );
}
