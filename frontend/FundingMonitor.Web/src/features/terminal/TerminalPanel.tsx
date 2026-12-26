import { useState } from "react";
import { useNavigate } from "react-router";
import { STORAGE_KEYS } from "../../config/storageKeys";
import { useLocalStorage } from "../../shared/hooks/useLocalStorage";
import { useNow } from "../../shared/hooks/useNow";
import { formatNumber } from "../../shared/lib/format";
import { money, moneyTone, signedMoney } from "../../shared/lib/money";
import { roleColor } from "../../shared/lib/roleColor";
import { SegmentedControl } from "../../shared/ui/SegmentedControl";
import type { FundingArbitrageDto } from "../../types";
import { Row, Section, TerminalShell } from "./TerminalLayout";
import { BookView, CoinsIcon, Field, LegLine, PairLine, PaybackValue, PaymentLine, Toggle } from "./TerminalLines";
import { DEFAULT_TAKER_FEES, calculateEntry, withBookPrices, calculateProtection, coinName, formatLevel, isLeverageInvalid, parseAmount, paybackByPayments, paybackText, positionDraft, signedShare } from "./terminalModel";
import { useOrderBooks } from "./useOrderBooks";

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
  // Times until payments count from now.
  const now = useNow(60_000);
  const [booksOpen, setBooksOpen] = useState(false);
  // Coins are per pair, so only the size in USDT is saved; the coin input lives while the page is open.
  const [sizeUnit, setSizeUnit] = useState<"usd" | "coins">("usd");
  const [coinsText, setCoinsText] = useState("");
  const [riskOpen, setRiskOpen] = useLocalStorage(STORAGE_KEYS.terminalRiskOpen, true, (value) => typeof value === "boolean");
  const navigate = useNavigate();
  const orderBooks = useOrderBooks(
    [{ exchange: row.exchangeA, symbol: row.symbolA }, { exchange: row.exchangeB, symbol: row.symbolB }], open);

  if (!open) return <TerminalShell name="входа" open={false} onOpenChange={setOpen}>{null}</TerminalShell>;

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
    <TerminalShell name="входа" open onOpenChange={setOpen}>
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
              options={[{ value: "usd", label: "$", title: "Размер в USDT" }, { value: "coins", label: <CoinsIcon />, title: `Размер в монетах ${coin}` }]} />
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
              <span style={{ color: moneyTone(result.entrySpreadUsd) }}>{signedMoney(result.entrySpreadUsd)}</span>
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
              <span className="font-semibold" style={{ color: moneyTone(net) }}>{result.bookShortfall && "≤ "}{signedMoney(net)}</span>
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
            <span style={{ color: moneyTone(result.payback.current.dailyUsd) }}>{signedMoney(result.payback.current.dailyUsd)}</span>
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
    </TerminalShell>
  );
}
