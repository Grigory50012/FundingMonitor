import { useEffect, useState, type ReactNode } from "react";
import { useNavigate } from "react-router";
import { STORAGE_KEYS } from "../../config/storageKeys";
import { useLocalStorage } from "../../shared/hooks/useLocalStorage";
import { formatNumber } from "../../shared/lib/format";
import { Panel } from "../../shared/ui/Panel";
import { SegmentedControl } from "../../shared/ui/SegmentedControl";
import type { FundingArbitrageDto } from "../../types";
import { DEFAULT_TAKER_FEES, calculateEntry, withBookPrices, calculateProtection, coinName, formatLevel, formatPayback, formatPayments, isLeverageInvalid, parseAmount, paybackByPayments, type BookLevel, type CalculatorLeg, type OrderBook, type Payback, type PaymentPayback, type ProtectionPair } from "./terminalModel";
import { useOrderBooks } from "./useOrderBooks";
import type { PositionDraft } from "../positions/positionsModel";

/** Slippage above this share is shown as a warning. */
const SLIPPAGE_WARNING = 0.001;
const BOOK_ROWS = 5;
const compact = new Intl.NumberFormat("ru-RU", { notation: "compact", maximumFractionDigits: 1 });


const money = (value: number) => `${formatNumber(Math.abs(value), { minimumFractionDigits: 2, maximumFractionDigits: 2 })} $`;
const signedMoney = (value: number) => `${value > 0 ? "+" : value < 0 ? "−" : ""}${money(value)}`;
const tone = (value: number) => value > 0 ? "var(--tg-positive)" : value < 0 ? "var(--tg-negative)" : undefined;
const time = new Intl.DateTimeFormat("ru", { hour: "2-digit", minute: "2-digit" });

const isAmountInvalid = (value: string) => value.trim() !== "" && parseAmount(value) === undefined && value.trim() !== "0";

function Field({ label, title, value, onChange, unit, width, className = "", isInvalid = isAmountInvalid }: {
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

function Row({ label, title, children }: { label: string; title?: string; children: ReactNode }) {
  return (
    <div className="flex items-baseline justify-between gap-3 py-px" title={title}>
      <span className="text-[var(--tg-text-secondary)]">{label}</span>
      <span className="text-right tabular-nums">{children}</span>
    </div>
  );
}

/** Two overlapping coins for the size unit switch; the text stays for screen readers. */
function CoinIcon() {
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

/**
 * A titled group of the terminal: the title sits in the dividing line to save height.
 * With `onToggle` the title collapses the group down to that line.
 */
function Section({ title, first, open = true, onToggle, hint, children }: {
  title: string; first?: boolean; open?: boolean; onToggle?: () => void; hint?: string; children: ReactNode;
}) {
  const heading = "text-[11px] font-semibold text-[var(--tg-text-secondary)]";
  return (
    <section className={first ? "" : "mt-2"}>
      <div className={`${open ? "mb-1" : ""} flex items-center gap-2`}>
        {onToggle ? (
          <h3 className={heading}>
            <button type="button" className="hover:text-[var(--tg-text)]" title={hint} aria-expanded={open} onClick={onToggle}>
              {title} {open ? "▴" : "▾"}
            </button>
          </h3>
        ) : <h3 className={heading}>{title}</h3>}
        <span className="h-px flex-1 bg-[var(--tg-border)]" />
      </div>
      {open && children}
    </section>
  );
}

/** Quiet expand/collapse link for optional details. */
function Toggle({ open, onToggle, children }: { open: boolean; onToggle: () => void; children: ReactNode }) {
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
function PaymentLine({ leg, now }: { leg: CalculatorLeg; now: number }) {
  const at = leg.nextFundingTime!;
  const daily = leg.dailyUsd == null ? "" : `; ${formatNumber(24 / leg.intervalHours!)} выпл. в сутки — ${signedMoney(leg.dailyUsd)}`;
  return (
    <Row label={`Выплата ${leg.exchange}`}
      title={`${leg.role}: по текущей ставке на ${money(leg.notionalUsd)}, через ${formatPayback(Math.max(0, (at - now) / 3_600_000))}${daily}`}>
      <span className="text-[var(--tg-text-secondary)]">{time.format(at)}{leg.intervalHours != null && ` · ${schedule(leg.intervalHours)}`} </span>
      <span style={{ color: tone(leg.nextPaymentUsd) }}>{signedMoney(leg.nextPaymentUsd)}</span>
    </Row>
  );
}

const percent = (share: number) => `${formatNumber(share * 100, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}%`;

function LegLine({ leg }: { leg: CalculatorLeg }) {
  const unit = leg.symbol.replace(/-USDT$/, "");
  const fill = leg.entryFill;
  return (
    <div>
      <Row label={`${leg.role} ${leg.exchange}`}
        title={`Количество в единицах контракта биржи${leg.multiplier !== 1 ? ` (${unit} — пачка по ${formatNumber(leg.multiplier)} монет)` : ""}, вход по ${leg.role === "Short" ? "bid" : "ask"}`}>
        <span style={{ color: leg.role === "Short" ? "var(--tg-negative)" : "var(--tg-positive)" }}>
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
function BookView({ leg, book }: { leg: CalculatorLeg; book: OrderBook }) {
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

const signedShare = (move: number) => `${move > 0 ? "+" : "−"}${formatNumber(Math.abs(move) * 100, { maximumFractionDigits: 0 })}%`;
const roleColor = (role: "Short" | "Long") => role === "Short" ? "var(--tg-negative)" : "var(--tg-positive)";

function PairLine({ label, pair }: { label: string; pair: ProtectionPair }) {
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
function PaybackValue({ payback, fallback, now }: { payback: PaymentPayback | null | undefined; fallback: Payback; now: number }) {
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

/** Payback as a bare duration; "—" when it never pays back. */
function paybackText(payback: Payback | null) {
  return payback?.hours == null ? "—" : formatPayback(payback.hours);
}

/** The calculated position for the positions page: size per leg and the entry price from the book. */
function positionDraft(row: FundingArbitrageDto, legs: readonly CalculatorLeg[]): PositionDraft {
  const [short, long] = [legs.find((item) => item.role === "Short"), legs.find((item) => item.role === "Long")];
  // Six significant digits: the user corrects them to the fills anyway, and 3449,52482795 reads as noise.
  const round = (value: number | undefined) => value === undefined ? undefined : Number(value.toPrecision(6));
  return {
    symbol: row.symbol,
    shortExchange: row.shortExchange,
    longExchange: row.longExchange,
    shortQuantity: round(short?.quantity),
    longQuantity: round(long?.quantity),
    shortEntryPrice: round(short ? short.entryFill?.averagePrice ?? short.entryPrice : undefined),
    longEntryPrice: round(long ? long.entryFill?.averagePrice ?? long.entryPrice : undefined),
  };
}

/**
 * Entry calculator next to the chart: size → coins per leg, the cost of entering and exiting
 * and how fast funding pays it back. Nothing is saved but the size, the fees and whether it is open.
 */
export function TerminalPanel({ row }: { row: FundingArbitrageDto }) {
  const [open, setOpen] = useLocalStorage(STORAGE_KEYS.terminalOpen, true, (value) => typeof value === "boolean");
  const [size, setSize] = useLocalStorage(STORAGE_KEYS.terminalSize, "1000", (value) => typeof value === "string");
  const [fees, setFees] = useLocalStorage<Record<string, string>>(STORAGE_KEYS.terminalFees, DEFAULT_TAKER_FEES,
    (value) => !!value && typeof value === "object" && Object.values(value).every((item) => typeof item === "string"));
  const [leverage, setLeverage] = useLocalStorage(STORAGE_KEYS.terminalLeverage, "3", (value) => typeof value === "string");
  const [now, setNow] = useState(() => Date.now());
  // Times until payments count from now: refresh it every minute while the page is open.
  useEffect(() => {
    const timer = setInterval(() => setNow(Date.now()), 60_000);
    return () => clearInterval(timer);
  }, []);
  const [booksOpen, setBooksOpen] = useState(false);
  // Coins are per pair, so only the size in USDT is saved; the coin input lives while the page is open.
  const [sizeUnit, setSizeUnit] = useState<"usd" | "coins">("usd");
  const [coinsText, setCoinsText] = useState("");
  const [riskOpen, setRiskOpen] = useLocalStorage(STORAGE_KEYS.terminalRiskOpen, true, (value) => typeof value === "boolean");
  const navigate = useNavigate();
  const orderBooks = useOrderBooks(
    [{ exchange: row.exchangeA, symbol: row.symbolA }, { exchange: row.exchangeB, symbol: row.symbolB }], open);

  if (!open) {
    return (
      <Panel className="flex w-9 shrink-0 flex-col items-center py-2">
        <button type="button" className="icon-button" onClick={() => setOpen(true)} title="Открыть терминал входа" aria-label="Открыть терминал входа">‹</button>
        <span className="mt-3 panel-text text-[var(--tg-text-secondary)] [writing-mode:vertical-rl]">Терминал входа</span>
      </Panel>
    );
  }

  const exchanges = row.shortExchange === row.exchangeA ? [row.exchangeA, row.exchangeB] : [row.exchangeB, row.exchangeA];
  const feeFor = (exchange: string) => fees[exchange] ?? DEFAULT_TAKER_FEES[exchange] ?? "0,05";
  const parseFee = (value: string) => value.trim() === "0" ? 0 : parseAmount(value);
  const shortSymbol = row.shortExchange === row.exchangeA ? [row.symbolA, row.multiplierA] as const : [row.symbolB, row.multiplierB] as const;
  const coin = coinName(...shortSymbol);
  // Prices from the same books the fills walk: entry spread and slippage are measured from one moment.
  const result = calculateEntry(withBookPrices(row, orderBooks.books), {
    sizeUsd: sizeUnit === "usd" ? parseAmount(size) ?? 0 : 0,
    coins: sizeUnit === "coins" ? parseAmount(coinsText) ?? 0 : undefined,
    takerFeePercent: Object.fromEntries(exchanges.flatMap((exchange) => {
      const fee = parseFee(feeFor(exchange));
      return fee === undefined ? [] : [[exchange, fee]];
    })),
    books: orderBooks.books,
  });
  const protection = result ? calculateProtection(result, { leverage: parseAmount(leverage) ?? 0 }) : null;
  // Net result of entering and exiting, rounded to cents so a near-zero value is neither green nor red.
  const net = result ? Math.round(-result.costUsd * 100) / 100 : 0;
  // Switching the unit keeps the position: the other value is taken from the current result.
  const changeSizeUnit = (unit: "usd" | "coins") => {
    if (unit === sizeUnit) return;
    if (result && unit === "coins") setCoinsText(formatNumber(result.coins, { maximumFractionDigits: result.coins < 10 ? 4 : 0 }));
    if (result && unit === "usd") setSize(formatNumber(result.sizeUsd, { maximumFractionDigits: 0 }));
    setSizeUnit(unit);
  };

  return (
    <Panel className="flex w-[320px] shrink-0 flex-col overflow-y-auto! p-3 panel-text">
      <div className="mb-1.5 flex items-center justify-between">
        <h2 className="panel-title">Терминал входа</h2>
        <button type="button" className="icon-button" onClick={() => setOpen(false)} title="Свернуть терминал входа" aria-label="Свернуть терминал входа">›</button>
      </div>

      <Section title="Позиция" first>
        <div className="grid gap-1">
          <div className="flex gap-1">
            {sizeUnit === "usd" ? (
              <Field className="flex-1" label="Размер ноги" title="Размер каждой ноги в USDT; на обеих биржах — одинаковое число монет. Сохраняется в браузере"
                value={size} onChange={setSize} unit="$" width="7ch" />
            ) : (
              <Field className="flex-1" label="Размер ноги" title={`Число монет ${coin} на каждой ноге; на обеих биржах одинаковое`}
                value={coinsText} onChange={setCoinsText} unit={coin} width="7ch" />
            )}
            <SegmentedControl ariaLabel="Размер ноги в" value={sizeUnit} onChange={changeSizeUnit}
              options={[{ value: "usd", label: "$", title: "Размер в USDT" }, { value: "coins", label: <CoinIcon />, title: `Размер в монетах ${coin}` }]} />
          </div>
          {sizeUnit === "coins" && result && (
            <div className="px-1 text-[11px] tabular-nums text-[var(--tg-text-tertiary)]" title="По средней цене входа обеих ног">
              ≈ {money(result.sizeUsd)} на ногу
            </div>
          )}
          <Field label="Плечо" title="Плечо обеих ног, от 1 до 125" value={leverage} onChange={setLeverage} unit="×" width="4ch"
            isInvalid={isLeverageInvalid} />
        </div>
        {!result ? (
          <p className="mt-2 text-[var(--tg-text-secondary)]">{sizeUnit === "usd" ? "Введите размер ноги в USDT." : `Введите число монет ${coin}.`}</p>
        ) : (
          <div className="mt-2">
            <LegLine leg={result.legs[0]} />
            <LegLine leg={result.legs[1]} />
            {protection && (
              <Row label="Маржа" title={`На каждую ногу — размер ноги / плечо; всего ${money(protection.totalMarginUsd)} на двух биржах`}>
                {money(protection.marginPerLegUsd[0])} + {money(protection.marginPerLegUsd[1])}
              </Row>
            )}
            {orderBooks.failed.length > 0 && (
              <p className="text-[11px] text-[var(--tg-text-tertiary)]">
                Стакан {orderBooks.failed.join(" и ")} недоступен — расчёт по лучшей цене
              </p>
            )}
            {result.legs.every((item) => orderBooks.books[item.exchange]) && (
              <>
                <Toggle open={booksOpen} onToggle={() => setBooksOpen(!booksOpen)}>Стаканы</Toggle>
                {booksOpen && (
                  <div className="mt-1 flex gap-2">
                    {result.legs.map((item) => <BookView key={item.exchange} leg={item} book={orderBooks.books[item.exchange]!} />)}
                  </div>
                )}
              </>
            )}
          </div>
        )}
      </Section>

      <Section title="Затраты">
        <div className="grid gap-1">
          {exchanges.map((exchange) => (
            <Field key={exchange} label={`Комиссия ${exchange}`} title={`Ваша комиссия taker на ${exchange}, %. Сохраняется в браузере`}
              value={feeFor(exchange)} onChange={(value) => setFees({ ...fees, [exchange]: value })} unit="%" width="5ch" />
          ))}
        </div>
        {result && (
          <div className="mt-2">
            <Row label="Спред цены на входе" title="Bid шорта − ask лонга на одинаковое число монет. Плюс — вход по выгодной цене">
              <span style={{ color: tone(result.entrySpreadUsd) }}>{signedMoney(result.entrySpreadUsd)}</span>
            </Row>
            <Row label="Комиссии вход + выход" title={`Вход ${money(result.entryFeesUsd)} и выход ${money(result.exitFeesUsd)} по вашим ставкам taker`}>
              {signedMoney(-(result.entryFeesUsd + result.exitFeesUsd))}
            </Row>
            {result.slippageUsd && (
              <Row label="Проскальзывание вход + выход"
                title={`Насколько цены исполнения на этот размер хуже лучших по текущим стаканам: вход ${money(result.slippageUsd.entry)}, выход ${money(result.slippageUsd.exit)} (шорт откупает из ask, лонг продаёт в bid)`}>
                <span style={{ color: result.bookShortfall ? "var(--tg-warning)" : undefined }}>{signedMoney(-(result.slippageUsd.entry + result.slippageUsd.exit))}</span>
              </Row>
            )}
            <Row label="Итого" title="Спред цены на входе минус комиссии и проскальзывание входа и выхода: плюс — вход и выход в прибыль ещё до фандинга, минус — затраты, которые фандинг должен окупить. Считается, что к выходу спред цены закроется">
              <span className="font-semibold" style={{ color: tone(net) }}>{result.bookShortfall && "≤ "}{signedMoney(net)}</span>
            </Row>
          </div>
        )}
      </Section>

      {result && (
        <Section title="Доход">
          {[...result.legs]
            .filter((item) => item.nextFundingTime != null)
            .sort((a, b) => a.nextFundingTime! - b.nextFundingTime!)
            .map((item) => <PaymentLine key={item.exchange} leg={item} now={now} />)}
          <Row label="Доход в сутки"
            title="Фандинг пары за сутки: по текущим ставкам — сумма выплат обеих ног за сутки, каждая на свой объём; 3д — по фактическим выплатам за 3 дня на размер ноги">
            <span style={{ color: tone(result.payback.current.dailyUsd) }}>{signedMoney(result.payback.current.dailyUsd)}</span>
            {result.payback.days3 && (
              <span className="text-[var(--tg-text-secondary)]"> · 3д {signedMoney(result.payback.days3.dailyUsd)}</span>
            )}
          </Row>
          <Row label="Окупаемость"
            title={`После какой выплаты фандинг по текущим ставкам покроет затраты и через сколько она; «—» — не окупается за год.\nПо доходу в сутки: ${paybackText(result.payback.current)}; по выплатам за 3 дня: ${result.payback.days3 ? paybackText(result.payback.days3) : "нет данных"}; за 7 дней: ${result.payback.days7 ? paybackText(result.payback.days7) : "нет данных"}`}>
            <PaybackValue payback={paybackByPayments(result.legs, result.costUsd, now)} fallback={result.payback.current} now={now} />
          </Row>
        </Section>
      )}

      {protection && (
        <Section title="Риск" open={riskOpen} onToggle={() => setRiskOpen(!riskOpen)}
          hint="Приблизительные ликвидации и пары ордеров SL и TP. Можно свернуть, если маржи на счёте с большим запасом">
          {protection.liquidation.map((item) => (
            <Row key={item.exchange} label={`Ликвидация ${item.exchange}`}
              title="Изолированная маржа, поддерживающая маржа 1% — приблизительно и с запасом. На кросс-марже ликвидация дальше и зависит от баланса счёта">
              <span style={{ color: roleColor(item.role) }}>≈ {formatLevel(item.price)}</span>
              <span className="text-[var(--tg-text-secondary)]"> {signedShare(item.move)}</span>
            </Row>
          ))}
          <div className="mt-0.5">
            <PairLine label="Если цена растёт" pair={protection.up} />
            <PairLine label="Если цена падает" pair={protection.down} />
          </div>
        </Section>
      )}

      {/* Actions at the bottom of the terminal, as plain buttons. */}
      {result && (
        <div className="mt-auto flex pt-3">
          <button type="button" className="dashboard-control font-normal"
            title="Вошли в позицию? Запишите её в «Мои позиции» с этим размером; цены входа — по текущему стакану, поправьте их на фактические"
            onClick={() => navigate("/positions", { state: { positionDraft: positionDraft(row, result.legs) } })}>
            Отслеживать позицию
          </button>
        </div>
      )}
    </Panel>
  );
}
