import { useState, type ReactNode } from "react";
import { STORAGE_KEYS } from "../../config/storageKeys";
import { useLocalStorage } from "../../shared/hooks/useLocalStorage";
import { formatNumber } from "../../shared/lib/format";
import { Panel } from "../../shared/ui/Panel";
import { DEFAULT_TAKER_FEES, fillPrice, parseAmount, type Fill } from "../terminal/terminalModel";
import { useOrderBooks } from "../terminal/useOrderBooks";
import { PositionForm } from "./PositionForm";
import { exitPlan, positionState, type ExitLeg, type PositionDto, type PositionRow, type SavePositionRequest } from "./positionsModel";
import { money, moneyTone, price, roleColor, signedMoney, signedPercent } from "./positionFormat";

/** Slippage above this share of the best price is shown in the warning colour, as in the entry terminal. */
const SLIPPAGE_WARNING = 0.001;

function Section({ title, first, children }: { title: string; first?: boolean; children: ReactNode }) {
  return (
    <section className={first ? "" : "mt-2"}>
      <div className="mb-1 flex items-center gap-2">
        <h3 className="text-[11px] font-semibold text-[var(--tg-text-secondary)]">{title}</h3>
        <span className="h-px flex-1 bg-[var(--tg-border)]" />
      </div>
      {children}
    </section>
  );
}

function Row({ label, title, children }: { label: ReactNode; title?: string; children: ReactNode }) {
  return (
    <div className="flex items-baseline justify-between gap-3 py-px" title={title}>
      <span className="text-[var(--tg-text-secondary)]">{label}</span>
      <span className="text-right tabular-nums">{children}</span>
    </div>
  );
}

const Money = ({ value }: { value: number }) => <span style={{ color: moneyTone(value) }}>{signedMoney(value)}</span>;

/** One leg closed through the book: its P&L, and under it the price and how far it walks the book. */
function ExitLegLine({ leg }: { leg: ExitLeg }) {
  const action = leg.role === "Short" ? "откуп" : "продажа";
  return (
    <div>
      <Row label={<><span style={{ color: roleColor(leg.role) }}>{leg.role}</span> {leg.exchange}</>}
        title="P&L ноги, если закрыть её сейчас по этой цене">
        <Money value={leg.pnlUsd} />
      </Row>
      <div className="flex justify-between gap-3 pb-0.5 text-[11px] tabular-nums text-[var(--tg-text-tertiary)]">
        <span title={leg.byBook ? "Средняя цена закрытия всей ноги по стакану" : "Стакан не загружен — по лучшей цене"}>
          {action} по {price(leg.price)}
        </span>
        {!leg.enough ? (
          <span className="text-[var(--tg-warning)]" title="Стакан, который отдаёт биржа, не покрывает ногу: остаток закроется хуже">
            стакана хватает на {money(leg.availableUsd ?? 0)}
          </span>
        ) : leg.byBook ? (
          <span style={{ color: leg.slippage > SLIPPAGE_WARNING ? "var(--tg-warning)" : undefined }}
            title="Насколько средняя цена закрытия хуже лучшей цены стакана">
            −{formatNumber(leg.slippage * 100, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}%
          </span>
        ) : <span>лучшая цена</span>}
      </div>
    </div>
  );
}

/** A destructive action asks once more in place, without a dialog. */
function ConfirmButton({ label, confirm, title, onConfirm, busy }: {
  label: string; confirm: string; title: string; onConfirm: () => void; busy: boolean;
}) {
  const [armed, setArmed] = useState(false);
  if (armed) {
    return (
      <>
        <button type="button" className="dashboard-control" style={{ color: "var(--tg-negative)" }} disabled={busy} onClick={onConfirm}>{confirm}</button>
        <button type="button" className="dashboard-control font-normal" onClick={() => setArmed(false)}>Отмена</button>
      </>
    );
  }
  return <button type="button" className="dashboard-control font-normal" title={title} onClick={() => setArmed(true)}>{label}</button>;
}

/**
 * Exit terminal of an open position: what closing it now gives — each leg through its book for its whole
 * size, the exit fees and the result — and correcting, closing or deleting the record. The position's
 * own values (P&L at the mark, spreads, payments) are in its row above.
 */
export function ExitTerminal({ position, row, coins, saving, busy, error, onSave, onClose, onDelete }: {
  position: PositionDto;
  row: PositionRow | undefined;
  coins: readonly string[];
  saving: boolean;
  busy: boolean;
  error: string | null;
  onSave: (request: SavePositionRequest, done: () => void) => void;
  onClose: () => void;
  onDelete: () => void;
}) {
  const [open, setOpen] = useLocalStorage(STORAGE_KEYS.exitTerminalOpen, true, (value) => typeof value === "boolean");
  const [editing, setEditing] = useState(false);
  // The same taker fees the user set in the entry terminal.
  const [fees] = useLocalStorage<Record<string, string>>(STORAGE_KEYS.terminalFees, DEFAULT_TAKER_FEES,
    (value) => !!value && typeof value === "object" && Object.values(value).every((item) => typeof item === "string"));
  const orderBooks = useOrderBooks([
    { exchange: position.shortExchange, symbol: position.shortSymbol },
    { exchange: position.longExchange, symbol: position.longSymbol },
  ], open && Boolean(row));

  if (!open) {
    return (
      <Panel className="flex w-9 shrink-0 flex-col items-center py-2">
        <button type="button" className="icon-button" onClick={() => setOpen(true)} title="Открыть терминал выхода" aria-label="Открыть терминал выхода">‹</button>
        <span className="mt-3 panel-text text-[var(--tg-text-secondary)] [writing-mode:vertical-rl]">Терминал выхода</span>
      </Panel>
    );
  }

  const state = positionState(position, row);
  const fills: Record<string, Fill | null> = {};
  for (const leg of state.legs) {
    const book = orderBooks.books[leg.exchange];
    // The short buys back at the asks, the long sells into the bids.
    fills[leg.exchange] = book ? fillPrice(leg.role === "Short" ? book.asks : book.bids, leg.quantity) : null;
  }
  const feeText = (exchange: string) => fees[exchange] ?? DEFAULT_TAKER_FEES[exchange] ?? "0,05";
  const feePercent = Object.fromEntries(state.legs.map((leg) => [leg.exchange, parseAmount(feeText(leg.exchange)) ?? 0]));
  const plan = exitPlan(state, fills, feePercent);

  return (
    <Panel className="flex w-[320px] shrink-0 flex-col overflow-y-auto! p-3 panel-text">
      <div className="mb-1.5 flex items-center justify-between">
        <h2 className="panel-title">Терминал выхода</h2>
        <button type="button" className="icon-button" onClick={() => setOpen(false)} title="Свернуть терминал выхода" aria-label="Свернуть терминал выхода">›</button>
      </div>

      {editing ? (
        <PositionForm initial={position} coins={coins} saving={saving} error={error} compact
          onCancel={() => setEditing(false)} onSave={(request) => onSave(request, () => setEditing(false))} />
      ) : (
        <>
          <Section title="Закрыть сейчас" first>
            {!plan ? (
              <p className="text-[var(--tg-text-secondary)]">Пары сейчас нет в котировках — посчитать закрытие нельзя.</p>
            ) : (
              <>
                {plan.legs.map((leg) => <ExitLegLine key={leg.role} leg={leg} />)}
                {orderBooks.failed.length > 0 && (
                  <p className="text-[11px] text-[var(--tg-text-tertiary)]">Стакан {orderBooks.failed.join(" и ")} недоступен — по лучшей цене</p>
                )}
                <Row label="Спред цены на выход" title="Цена откупа шорта над ценой продажи лонга за одну монету, по стакану на размер ног">
                  {plan.spreadPercent != null ? signedPercent(plan.spreadPercent) : "—"}
                </Row>
                {plan.slippageUsd > 0.005 && (
                  <Row label="Проскальзывание" title="Насколько закрытие на весь размер хуже лучших цен стаканов; уже учтено в P&L ног">
                    {signedMoney(-plan.slippageUsd)}
                  </Row>
                )}
                <Row label="Комиссии выхода"
                  title={`Taker на весь размер каждой ноги: ${state.legs.map((leg) => `${leg.exchange} ${feeText(leg.exchange)}%`).join(", ")}. Ставки задаются в терминале входа`}>
                  {signedMoney(-plan.feesUsd)}
                </Row>
                <Row label="Итого при закрытии" title="P&L обеих ног по ценам закрытия минус комиссии выхода">
                  <span className="font-semibold" style={{ color: moneyTone(plan.netUsd) }}>{plan.shortfall && "≤ "}{signedMoney(plan.netUsd)}</span>
                </Row>
                <p className="pt-0.5 text-[11px] text-[var(--tg-text-tertiary)]">Без выплат финансирования и комиссий входа.</p>
              </>
            )}
          </Section>

          {position.note && (
            <Section title="Заметка">
              <p className="text-[var(--tg-text-secondary)] break-words">{position.note}</p>
            </Section>
          )}

          {error && <p className="mt-2 text-[11px] text-[var(--tg-negative)]">{error}</p>}
          {/* Actions at the bottom of the terminal, as plain buttons. */}
          <div className="mt-auto flex flex-wrap items-center gap-1.5 pt-3">
            <button type="button" className="dashboard-control font-normal" onClick={() => setEditing(true)}
              title="Поправить размер, цены входа, биржи или заметку — например, после докупки или частичного закрытия">
              Изменить
            </button>
            <ConfirmButton label="Закрыть позицию" confirm="Закрыть" busy={busy} onConfirm={onClose}
              title="Отметить позицию закрытой: она уйдёт из списка, запись сохранится для журнала. На биржах ничего не закрывается" />
            <ConfirmButton label="Удалить" confirm="Удалить запись" busy={busy} onConfirm={onDelete}
              title="Удалить запись, внесённую по ошибке. Завершённую сделку лучше закрыть" />
          </div>
        </>
      )}
    </Panel>
  );
}
