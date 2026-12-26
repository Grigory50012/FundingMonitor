import { ExchangeLink } from "../../../entities/exchange/ExchangeLink";
import { NUMBER_LOCALE } from "../../../shared/lib/format";
import type { PriceFormat } from "../../../shared/lib/priceFormat";
import { PriceValue } from "../../../shared/ui/PriceValue";
import type { Leg } from "../arbitrageRowModel";
import {
  atRateLimit, calcFundingRate, formatAge, formatRateLimit, formatTimeUntil, fundingEffect, legMark, liquidityCaption, staleAge,
} from "../arbitrageTableModel";
import { cellBorder, formatFundingRate, moneyColor, QUIET_TEXT, type CellBorder } from "./tableStyles";

function formatInterval(hours: number | null, paymentsPerDay: number) {
  return hours !== null && hours > 0 ? `${hours} ч · ${paymentsPerDay} вып./день` : "—";
}

/** Quiet "×1000" or the exchange's own ticker when it names the coin differently (1000PEPE, PUMPFUN). */
function LegMark({ leg, coin }: { leg: Leg; coin: string }) {
  const mark = legMark(leg.exchange, leg.symbol, leg.multiplier, coin);
  if (mark == null) return null;
  return (
    <span
      className="panel-caption tabular-nums max-w-full truncate cursor-help"
      style={QUIET_TEXT}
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

/** Role, exchange badge and the leg's marks. */
export function ExchangeCell({ leg, coin, now, border = cellBorder }: { leg: Leg; coin: string; now: number; border?: CellBorder }) {
  return (
    <td className="px-2 py-2" style={border}>
      {/* Fixed-width group centred under the header; the badge has a fixed width so Short/Long line up. */}
      <div className="mx-auto flex w-fit items-center gap-1.5">
        <span
          className="w-9 shrink-0 text-left panel-text font-semibold"
          style={{ color: leg.role === "long" ? "var(--tg-positive)" : leg.role === "short" ? "var(--tg-negative)" : undefined }}
        >
          {leg.role === "long" ? "Long" : leg.role === "short" ? "Short" : "—"}
        </span>
        <ExchangeLink exchange={leg.exchange} url={leg.url} className="w-[4.75rem]" />
        {/* A fixed-width slot in every row, so marks take their own room instead of running into the
            price column, and badges stay aligned whether a row has marks or not. The exchange ticker
            and the stale warning are stacked. */}
        <span className="flex w-[2.75rem] shrink-0 flex-col items-start leading-tight">
          <LegMark leg={leg} coin={coin} />
          <StaleMark leg={leg} now={now} />
        </span>
      </div>
    </td>
  );
}

/** Entry price, with the leg's 24h volume and open interest under it; only a low volume is coloured. */
export function PriceCell({ leg, format, border = cellBorder }: { leg: Leg; format: PriceFormat; border?: CellBorder }) {
  const liquidity = liquidityCaption(leg.volume24hUsd, leg.openInterestUsd);
  return (
    <td className="px-4 py-2 text-center" style={border}>
      <PriceValue value={leg.role === "short" ? leg.bid : leg.ask} format={format} className="panel-value whitespace-nowrap" />
      {liquidity && (
        <p
          className="panel-caption whitespace-nowrap"
          style={QUIET_TEXT}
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

/**
 * Funding rate and next payment of the leg. The rate is coloured by its effect on the position:
 * green when the leg receives funding, red when it pays.
 */
export function FundingCells({ leg, now, border = cellBorder }: { leg: Leg; now: number; border?: CellBorder }) {
  if (!leg.funding) return null;
  const percent = calcFundingRate(leg.funding.rate);
  const effect = fundingEffect(percent, leg.role);
  const limit = formatRateLimit(leg.funding.cap, leg.funding.floor);
  const title = [
    effect == null || effect === 0 ? null
      : `${leg.role === "short" ? "Short" : "Long"} ${effect > 0 ? "получает" : "платит"} ${formatFundingRate(Math.abs(percent))} за выплату`,
    limit && `Лимит ставки на ${leg.exchange}: ${limit} за выплату${atRateLimit(leg.funding.rate, leg.funding.cap, leg.funding.floor) ? " — ставка у лимита" : ""}`,
    leg.funding.held && `${leg.exchange} ещё не дала прогноз на новый интервал: показана ставка перед выплатой`,
  ].filter(Boolean).join("\n") || undefined;
  const nextPayment = Date.parse(leg.funding.nextFundingTime);
  return (
    <>
      <td className="px-4 py-2 text-center" style={border} title={title}>
        <p className="panel-value" style={{ color: moneyColor(effect) }}>{formatFundingRate(percent)}</p>
        <p className="panel-caption" style={QUIET_TEXT}>
          {formatInterval(leg.funding.intervalHours, leg.funding.payments)}
        </p>
      </td>
      <td className="px-4 py-2 text-center" style={border}>
        <p>{new Date(leg.funding.nextFundingTime).toLocaleTimeString(NUMBER_LOCALE, { hour: "2-digit", minute: "2-digit" })}</p>
        <p className="panel-caption" style={QUIET_TEXT}>
          {Number.isFinite(nextPayment) &&
            (nextPayment <= now ? "выплата сейчас" : `через ${formatTimeUntil(nextPayment - now)}`)}
        </p>
      </td>
    </>
  );
}
