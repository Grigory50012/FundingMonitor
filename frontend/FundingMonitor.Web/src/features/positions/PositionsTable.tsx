import type { ReactNode } from "react";
import { CoinIcon } from "../../entities/coin/CoinIcon";
import { coinOf } from "../../entities/coin/model";
import { ExchangeLink } from "../../entities/exchange/ExchangeLink";
import { formatNumber } from "../../shared/lib/format";
import { money, moneyTone, signedMoney } from "../../shared/lib/money";
import { roleColor } from "../../shared/lib/roleColor";
import { cellBorder, innerBorder, type CellBorder } from "../arbitrage/table/tableStyles";
import { HEDGE_TOLERANCE, positionState, type PositionDto, type PositionLeg, type PositionRow, type PositionState } from "./positionsModel";
import { formatClock, formatDateTime, price, quantity, signedPercent } from "./positionFormat";

/** Column widths in %, fixed so live values never shift the columns. */
const COLUMN_WIDTHS = [8, 14, 9, 8, 8, 8, 9, 8, 9, 9, 10];

const caption = "panel-caption text-[var(--tg-text-tertiary)] tabular-nums";
const dash = <span className="text-[var(--tg-text-tertiary)]">—</span>;
const headerStyle = { backgroundColor: "var(--tg-bg-secondary)", color: "var(--tg-text-secondary)", borderColor: "var(--tg-border)" };

function Header({ children, title }: { children: ReactNode; title?: string }) {
  return (
    <th scope="col" className="sticky top-0 z-20 border-b px-2 py-3 text-center font-medium [.standalone_&]:py-1.5" style={headerStyle}>
      <span title={title}>{children}</span>
    </th>
  );
}

/** A pair-wide cell: spans the short and long rows of the position. */
function PairCell({ children, title }: { children: ReactNode; title?: string }) {
  return <td className="px-2 py-2 text-center align-middle tabular-nums" rowSpan={2} style={cellBorder} title={title}>{children}</td>;
}

function Signs({ state }: { state: PositionState }) {
  const uneven = state.hedgeImbalance != null && Math.abs(state.hedgeImbalance) > HEDGE_TOLERANCE;
  if (!uneven && state.quoted) return null;
  return (
    <span className="mt-0.5 flex justify-center gap-1.5 panel-caption font-semibold">
      {uneven && (
        <span className="text-[var(--tg-negative)]" title={`Ноги не равны: ${state.hedgeImbalance! > 0 ? "шорт" : "лонг"} больше на ${formatNumber(Math.abs(state.hedgeImbalance!) * 100, { maximumFractionDigits: 1 })}% в монетах — хедж неровный, позиция зависит от цены`}>
          ≠ноги
        </span>
      )}
      {!state.quoted && <span className="text-[var(--tg-warning)]" title="Пары сейчас нет в котировках: биржа не отвечает или контракт снят с торгов">нет цен</span>}
    </span>
  );
}

/** A positive rate is paid by longs to shorts: the short receives it, the long pays. */
const receives = (leg: PositionLeg) => (leg.role === "Short" ? 1 : -1) * (leg.fundingRate ?? 0) >= 0;

/** The cells of one leg: exchange, size, entry, mark, the leg's P&L, its funding rate and next payment. */
function LegCells({ leg, border }: { leg: PositionLeg; border: CellBorder }) {
  const cell = "px-2 py-2 text-center tabular-nums whitespace-nowrap";
  return (
    <>
      <td className="px-2 py-2" style={border}>
        <div className="mx-auto flex w-fit items-center gap-2">
          <span className="w-9 shrink-0 text-left font-semibold" style={{ color: roleColor(leg.role) }}>{leg.role}</span>
          <ExchangeLink exchange={leg.exchange} url={leg.url} className="w-[5.5rem]" />
        </div>
      </td>
      <td className={cell} style={border} title={`${quantity(leg.quantity)} ${leg.symbol}${leg.notionalUsd != null ? `; стоимость по маркировке ${money(leg.notionalUsd)}` : ""}`}>
        {quantity(leg.quantity)} <span className="text-[var(--tg-text-secondary)]">{coinOf(leg.symbol)}</span>
      </td>
      <td className={cell} style={border} title="Средняя цена входа">{price(leg.entryPrice)}</td>
      <td className={cell} style={border} title="Цена маркировки: по ней биржа считает P&L и ликвидацию">
        {leg.markPrice != null ? price(leg.markPrice) : dash}
      </td>
      <td className={cell} style={border} title="Нереализованный P&L ноги по цене маркировки, как на бирже">
        {leg.pnlUsd != null ? <span style={{ color: moneyTone(leg.pnlUsd) }}>{signedMoney(leg.pnlUsd)}</span> : dash}
      </td>
      <td className={cell} style={border}
        title={leg.fundingRate != null ? `${leg.role} ${leg.exchange}: ставка ${formatNumber(leg.fundingRate * 100, { minimumFractionDigits: 4, maximumFractionDigits: 4 })}% за выплату — нога ${receives(leg) ? "получает" : "платит"}` : undefined}>
        {leg.fundingRate != null ? (
          <>
            <span style={{ color: receives(leg) ? "var(--tg-positive)" : "var(--tg-negative)" }}>
              {formatNumber(leg.fundingRate * 100, { minimumFractionDigits: 4, maximumFractionDigits: 4 })}%
            </span>
            {leg.intervalHours != null && leg.intervalHours > 0 && (
              <span className={`${caption} block`}>{formatNumber(leg.intervalHours, { maximumFractionDigits: 2 })} ч · {formatNumber(24 / leg.intervalHours, { maximumFractionDigits: 1 })} вып./день</span>
            )}
          </>
        ) : dash}
      </td>
      <td className={cell} style={border}
        title={leg.fundingRate != null ? `Ставка ${formatNumber(leg.fundingRate * 100, { maximumFractionDigits: 4 })}% на стоимость ноги по маркировке` : undefined}>
        {leg.nextFundingTime != null && leg.nextPaymentUsd != null ? (
          <>
            <span style={{ color: moneyTone(leg.nextPaymentUsd) }}>{signedMoney(leg.nextPaymentUsd)}</span>
            <span className={`${caption} block`}>в {formatClock(leg.nextFundingTime)}</span>
          </>
        ) : dash}
      </td>
    </>
  );
}

/**
 * Open positions in the style of the arbitrage table: two rows per position, Short then Long, for the
 * values of each leg; pair-wide values span both rows. Each position is valued at the current quotes
 * in its own direction; a click opens it. Without `onOpen` it is the single position at the top of the
 * position page: rows are not clickable and the last line is dropped.
 */
export function PositionsTable({ positions, rows, onOpen, symbolHeader }: {
  positions: readonly PositionDto[];
  rows: Record<string, PositionRow | undefined>;
  onOpen?: (position: PositionDto) => void;
  /** Replaces the «Монета» header, e.g. with the position page's back button. */
  symbolHeader?: ReactNode;
}) {
  const standalone = !onOpen;
  return (
    <table className={`w-full min-w-[1100px] table-fixed border-separate border-spacing-0 panel-text ${standalone ? "standalone [&_tbody_tr:last-child_td]:border-b-0! [&_tbody_td[rowspan]]:border-b-0!" : ""} [&_tbody_td]:border-b`}>
      <colgroup>{COLUMN_WIDTHS.map((width, index) => <col key={index} style={{ width: `${width}%` }} />)}</colgroup>
      <thead>
        <tr>
          <Header>{symbolHeader ?? "Монета"}</Header>
          <Header>Биржи</Header>
          <Header title="Размер ноги в единицах символа биржи">Размер</Header>
          <Header title="Средняя цена входа ноги">Вход</Header>
          <Header title="Цена маркировки: по ней биржи считают P&L и ликвидацию">Маркировка</Header>
          <Header title="Нереализованный P&L ноги по цене маркировки, как на бирже">P&L ноги</Header>
          <Header title="Ставка финансирования ноги за одну выплату и интервал выплат. Зелёная — нога получает (шорт при положительной ставке, лонг при отрицательной), красная — платит">Ставка</Header>
          <Header title="Ближайшая выплата ноги по текущей ставке на стоимость ноги по цене маркировки">Выплата</Header>
          <Header title="Спред цены за монету сейчас — по цене закрытия (ask шорта − bid лонга); ниже — при входе, по вашим ценам. Сделка на схождение зарабатывает, когда спред сейчас меньше спреда входа">Спред цены</Header>
          <Header title="APR шорта − APR лонга по текущим ставкам, со знаком: минус — позиция сейчас платит. Ниже — фандинг обеих ног за сутки">APR</Header>
          <Header title="Нереализованный P&L по цене маркировки, как на биржах; ниже — если закрыть сейчас по стакану. Без комиссий и выплат финансирования">P&L</Header>
        </tr>
      </thead>
      {positions.map((position) => {
        const state = positionState(position, rows[position.id]);
        const [short, long] = state.legs;
        const opened = Date.parse(position.openedAtUtc);
        const open = onOpen && (() => onOpen(position));
        return (
          <tbody key={position.id} tabIndex={open ? 0 : undefined} aria-label={`Позиция ${coinOf(position.symbol)}`}
            className={open ? "cursor-pointer transition-colors hover:bg-[color-mix(in_srgb,var(--tg-bg-tertiary)_50%,transparent)] focus-visible:outline-2 focus-visible:-outline-offset-2 focus-visible:outline-[var(--accent)]" : undefined}
            onClick={open} onKeyDown={open && ((event) => { if (event.key === "Enter") open(); })}>
            <tr>
              <td className="px-2 py-2 text-center align-middle" rowSpan={2} style={cellBorder}>
                <div className="panel-value inline-flex items-center gap-1">
                  <CoinIcon coin={coinOf(position.symbol)} assetType={rows[position.id]?.assetType} />
                  {coinOf(position.symbol)}
                </div>
                <div className={caption} title={position.note ?? "Когда позиция открыта"}>
                  с {Number.isFinite(opened) ? formatDateTime(opened) : "—"}{position.note ? " · ✎" : ""}
                </div>
                <Signs state={state} />
              </td>
              <LegCells leg={short} border={innerBorder} />
              <PairCell>
                <span title="Спред цены сейчас, по цене закрытия">{state.exitSpreadPercent != null ? signedPercent(state.exitSpreadPercent) : "—"}</span>
                <span className={`${caption} block`} title="Спред цены при входе, по вашим ценам входа">
                  вход {state.entrySpreadPercent != null ? signedPercent(state.entrySpreadPercent) : "—"}
                </span>
              </PairCell>
              <PairCell>
                <span className="panel-value" style={{ color: moneyTone(state.aprSpread) }}>{state.aprSpread != null ? signedPercent(state.aprSpread) : "—"}</span>
                {state.dailyUsd != null && (
                  <span className={`${caption} block`} title="Фандинг обеих ног за сутки по текущим ставкам">
                    <span style={{ color: moneyTone(state.dailyUsd) }}>{signedMoney(state.dailyUsd)}</span> в сутки
                  </span>
                )}
              </PairCell>
              <PairCell>
                <span className="panel-value" style={{ color: moneyTone(state.pnlUsd) }}>{state.pnlUsd != null ? signedMoney(state.pnlUsd) : "—"}</span>
                {state.exitPnlUsd != null && (
                  <span className={`${caption} block`} title="Если закрыть обе ноги сейчас: шорт откупается по ask, лонг продаётся по bid">
                    закрыть <span style={{ color: moneyTone(state.exitPnlUsd) }}>{signedMoney(state.exitPnlUsd)}</span>
                  </span>
                )}
              </PairCell>
            </tr>
            <tr>
              <LegCells leg={long} border={cellBorder} />
            </tr>
          </tbody>
        );
      })}
    </table>
  );
}
