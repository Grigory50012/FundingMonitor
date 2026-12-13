import { useState, type ReactNode } from "react";
import { STORAGE_KEYS } from "../../config/storageKeys";
import { useLocalStorage } from "../../shared/hooks/useLocalStorage";
import { formatNumber } from "../../shared/lib/format";
import { Panel } from "../../shared/ui/Panel";
import type { FundingArbitrageDto } from "../../types";
import { calculateEntry, calculateProtection, formatLevel, formatPayback, parseAmount, type CalculatorLeg, type Payback, type ProtectionPair } from "./terminalModel";

const DEFAULT_FEES: Record<string, string> = { Binance: "0,05", Bybit: "0,055", OKX: "0,05" };

const money = (value: number) => `${formatNumber(Math.abs(value), { minimumFractionDigits: 2, maximumFractionDigits: 2 })} $`;
const signedMoney = (value: number) => `${value > 0 ? "+" : value < 0 ? "−" : ""}${money(value)}`;
const tone = (value: number) => value > 0 ? "var(--tg-positive)" : value < 0 ? "var(--tg-negative)" : undefined;
const time = new Intl.DateTimeFormat("ru", { hour: "2-digit", minute: "2-digit" });

function Field({ label, title, value, onChange, unit, width }: {
  label: string; title: string; value: string; onChange: (value: string) => void; unit: string; width: string;
}) {
  const invalid = value.trim() !== "" && parseAmount(value) === undefined && value.trim() !== "0";
  return (
    <label className="dashboard-control cursor-text justify-between gap-1" title={title} data-invalid={invalid}>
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
    <div className="flex items-baseline justify-between gap-3 py-0.5" title={title}>
      <span className="text-[var(--tg-text-secondary)]">{label}</span>
      <span className="text-right tabular-nums">{children}</span>
    </div>
  );
}

function LegLine({ leg }: { leg: CalculatorLeg }) {
  const unit = leg.symbol.replace(/-USDT$/, "");
  return (
    <Row label={`${leg.role} ${leg.exchange}`}
      title={`Количество в единицах контракта биржи${leg.multiplier !== 1 ? ` (${unit} — пачка по ${formatNumber(leg.multiplier)} монет)` : ""}, вход по ${leg.role === "Short" ? "bid" : "ask"}`}>
      <span style={{ color: leg.role === "Short" ? "var(--tg-negative)" : "var(--tg-positive)" }}>
        {formatNumber(leg.quantity, { maximumFractionDigits: leg.quantity < 10 ? 4 : 0 })} {unit}
      </span>
    </Row>
  );
}

const signedShare = (move: number) => `${move > 0 ? "+" : "−"}${formatNumber(Math.abs(move) * 100, { maximumFractionDigits: 0 })}%`;
const roleColor = (role: "Short" | "Long") => role === "Short" ? "var(--tg-negative)" : "var(--tg-positive)";

function PairLine({ label, pair }: { label: string; pair: ProtectionPair }) {
  return (
    <div className="py-0.5">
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

function paybackText(payback: Payback | null) {
  return payback ? formatPayback(payback.hours) : "—";
}

/**
 * Entry calculator next to the chart: size → coins per leg, the cost of entering and exiting
 * and how fast funding pays it back. Nothing is saved but the size, the fees and whether it is open.
 */
export function TerminalPanel({ row }: { row: FundingArbitrageDto }) {
  const [open, setOpen] = useLocalStorage(STORAGE_KEYS.terminalOpen, true, (value) => typeof value === "boolean");
  const [size, setSize] = useLocalStorage(STORAGE_KEYS.terminalSize, "1000", (value) => typeof value === "string");
  const [fees, setFees] = useLocalStorage<Record<string, string>>(STORAGE_KEYS.terminalFees, DEFAULT_FEES,
    (value) => !!value && typeof value === "object" && Object.values(value).every((item) => typeof item === "string"));
  const [leverage, setLeverage] = useLocalStorage(STORAGE_KEYS.terminalLeverage, "3", (value) => typeof value === "string");
  const [now] = useState(() => Date.now());

  if (!open) {
    return (
      <Panel className="flex w-9 shrink-0 flex-col items-center py-2">
        <button type="button" className="icon-button" onClick={() => setOpen(true)} title="Открыть терминал" aria-label="Открыть терминал">‹</button>
        <span className="mt-3 panel-text text-[var(--tg-text-secondary)] [writing-mode:vertical-rl]">Терминал</span>
      </Panel>
    );
  }

  const exchanges = row.shortExchange === row.exchangeA ? [row.exchangeA, row.exchangeB] : [row.exchangeB, row.exchangeA];
  const feeFor = (exchange: string) => fees[exchange] ?? DEFAULT_FEES[exchange] ?? "0,05";
  const parseFee = (value: string) => value.trim() === "0" ? 0 : parseAmount(value);
  const result = calculateEntry(row, {
    sizeUsd: parseAmount(size) ?? 0,
    takerFeePercent: Object.fromEntries(exchanges.flatMap((exchange) => {
      const fee = parseFee(feeFor(exchange));
      return fee === undefined ? [] : [[exchange, fee]];
    })),
  });
  const protection = result ? calculateProtection(result, { leverage: parseAmount(leverage) ?? 0 }) : null;

  return (
    <Panel className="flex w-[320px] shrink-0 flex-col overflow-y-auto! p-3 panel-text">
      <div className="mb-2 flex items-center justify-between">
        <h2 className="panel-title">Терминал</h2>
        <button type="button" className="icon-button" onClick={() => setOpen(false)} title="Свернуть терминал" aria-label="Свернуть терминал">›</button>
      </div>

      <div className="grid gap-1.5">
        <Field label="Размер ноги" title="Размер каждой ноги в USDT; на обеих биржах — одинаковое число монет" value={size} onChange={setSize} unit="$" width="7ch" />
        {exchanges.map((exchange) => (
          <Field key={exchange} label={`Комиссия ${exchange}`} title={`Ваша комиссия taker на ${exchange}, %. Сохраняется в браузере`}
            value={feeFor(exchange)} onChange={(value) => setFees({ ...fees, [exchange]: value })} unit="%" width="5ch" />
        ))}
        <Field label="Плечо" title="Плечо обеих ног, от 1 до 125" value={leverage} onChange={setLeverage} unit="×" width="4ch" />
      </div>

      {!result ? (
        <p className="mt-3 text-[var(--tg-text-secondary)]">Введите размер ноги в USDT.</p>
      ) : (
        <div className="mt-3 grid gap-3">
          <section>
            <LegLine leg={result.legs[0]} />
            <LegLine leg={result.legs[1]} />
          </section>

          <section className="border-t border-[var(--tg-border)] pt-2">
            <Row label="Спред цены на входе" title="Bid шорта − ask лонга на одинаковое число монет. Плюс — вход по выгодной цене">
              <span style={{ color: tone(result.entrySpreadUsd) }}>{signedMoney(result.entrySpreadUsd)}</span>
            </Row>
            <Row label="Комиссии вход + выход" title={`Вход ${money(result.entryFeesUsd)} и выход ${money(result.exitFeesUsd)} по вашим ставкам taker`}>
              {signedMoney(-(result.entryFeesUsd + result.exitFeesUsd))}
            </Row>
            <Row label="Затраты" title="Комиссии входа и выхода минус спред цены на входе. Считается, что к выходу спред цены закроется">
              <span className="font-semibold">{result.costUsd > 0 ? money(result.costUsd) : `${signedMoney(-result.costUsd)} в плюс`}</span>
            </Row>
          </section>

          <section className="border-t border-[var(--tg-border)] pt-2">
            {result.nextPayment && (
              <Row label={`Выплата в ${time.format(result.nextPayment.timeMs)}`}
                title={`По текущим ставкам, через ${formatPayback(Math.max(0, (result.nextPayment.timeMs - now) / 3_600_000))}`}>
                <span style={{ color: tone(result.nextPayment.usd) }}>{signedMoney(result.nextPayment.usd)}</span>
              </Row>
            )}
            <Row label="Доход в сутки" title="Фандинг пары за сутки: по текущим ставкам и по фактическим выплатам за 3 дня">
              <span style={{ color: tone(result.payback.current.dailyUsd) }}>{signedMoney(result.payback.current.dailyUsd)}</span>
              {result.payback.days3 && (
                <span className="text-[var(--tg-text-secondary)]"> · 3д {signedMoney(result.payback.days3.dailyUsd)}</span>
              )}
            </Row>
            <Row label="Окупаемость" title="Через сколько фандинг покроет затраты: по текущим ставкам, по выплатам за 3 и 7 дней">
              <span className="font-semibold">{paybackText(result.payback.current)}</span>
              <span className="text-[var(--tg-text-secondary)]">
                {result.payback.days3 && ` · 3д ${paybackText(result.payback.days3)}`}
                {result.payback.days7 && ` · 7д ${paybackText(result.payback.days7)}`}
              </span>
            </Row>
          </section>

          {protection && (
            <section className="border-t border-[var(--tg-border)] pt-2">
              <Row label="Маржа" title={`На каждую ногу — размер ноги / плечо; всего ${money(protection.totalMarginUsd)} на двух биржах`}>
                {money(protection.marginPerLegUsd[0])} + {money(protection.marginPerLegUsd[1])}
              </Row>
              {protection.liquidation.map((item) => (
                <Row key={item.exchange} label={`Ликвидация ${item.exchange}`}
                  title="Изолированная маржа, поддерживающая маржа 1% — приблизительно и с запасом. На кросс-марже ликвидация дальше и зависит от баланса счёта">
                  <span style={{ color: roleColor(item.role) }}>≈ {formatLevel(item.price)}</span>
                  <span className="text-[var(--tg-text-secondary)]"> {signedShare(item.move)}</span>
                </Row>
              ))}
              <div className="mt-1">
                <PairLine label="Если цена растёт" pair={protection.up} />
                <PairLine label="Если цена падает" pair={protection.down} />
              </div>
            </section>
          )}
        </div>
      )}
    </Panel>
  );
}
