import { useState, type ReactNode } from "react";
import { coinOf } from "../../entities/coin/model";
import { EXCHANGES } from "../../entities/exchange/model";
import { roleColor } from "../../shared/lib/roleColor";
import { SegmentedControl } from "../../shared/ui/SegmentedControl";
import type { ExchangeType } from "../../types";
import { buildSaveRequest, formFromPosition, formSymbol, legSymbols, type FormField, type PositionDraft, type PositionDto, type PositionForm as Form, type SavePositionRequest } from "./positionsModel";
import { price } from "./positionFormat";
import { usePairSides } from "./usePositions";

function Input({ label, title, value, onChange, invalid, placeholder, width, unit, type = "text", list }: {
  label: ReactNode; title: string; value: string; onChange: (value: string) => void; invalid?: boolean;
  placeholder?: string; width: string; unit?: string; type?: string; list?: string;
}) {
  return (
    <label className="dashboard-control cursor-text justify-between" title={title} data-invalid={invalid || undefined}>
      <span className="text-[var(--tg-text-secondary)]">{label}</span>
      <span className="flex items-center gap-1">
        <input className="h-full min-w-0 bg-transparent text-right tabular-nums outline-none placeholder:text-[var(--tg-text-tertiary)]"
          style={{ width }} type={type} list={list} inputMode={type === "text" && !list ? "decimal" : undefined}
          value={value} placeholder={placeholder} aria-label={title} aria-invalid={invalid}
          onChange={(event) => onChange(event.target.value)} />
        {unit && <span className="opacity-70">{unit}</span>}
      </span>
    </label>
  );
}

function ExchangePicker({ role, value, other, onChange }: {
  role: "Short" | "Long"; value: string; other: string; onChange: (value: string) => void;
}) {
  return (
    <div className="flex items-center gap-1.5">
      <span className="font-semibold" style={{ color: roleColor(role) }}>{role}</span>
      <SegmentedControl ariaLabel={`Биржа ${role}`} value={value as ExchangeType} onChange={onChange}
        options={EXCHANGES.map((exchange) => ({ value: exchange, label: exchange, title: exchange === other ? "Эта биржа уже выбрана для другой ноги" : undefined }))} />
    </div>
  );
}

/**
 * Adding a position or correcting one: the coin, the exchanges of both sides, size and average entry
 * price of each leg as the exchange shows them. The exchange symbols come from the pair's quotes.
 */
export function PositionForm({ initial, coins, saving, error, onSave, onCancel, compact = false }: {
  initial: PositionDto | PositionDraft | null;
  coins: readonly string[];
  saving: boolean;
  error: string | null;
  onSave: (request: SavePositionRequest) => void;
  onCancel: () => void;
  /** One field per line, for the narrow terminal. */
  compact?: boolean;
}) {
  const [form, setForm] = useState<Form>(() => formFromPosition(initial, Date.now()));
  const [invalid, setInvalid] = useState<FormField[]>([]);
  const set = (field: FormField) => (value: string) => {
    setForm((current) => ({ ...current, [field]: value }));
    setInvalid((current) => current.filter((item) => item !== field));
  };
  const symbol = formSymbol(form.symbol);
  const sides = symbol && form.shortExchange && form.longExchange && form.shortExchange !== form.longExchange
    ? { symbol, shortExchange: form.shortExchange, longExchange: form.longExchange } : null;
  const pair = usePairSides(sides);
  const symbols = legSymbols(pair.row);
  const shortIsA = pair.row?.shortExchange === pair.row?.exchangeA;
  const shortBid = pair.row ? (shortIsA ? pair.row.bidPriceA : pair.row.bidPriceB) : undefined;
  const longAsk = pair.row ? (shortIsA ? pair.row.askPriceB : pair.row.askPriceA) : undefined;

  const submit = () => {
    const result = buildSaveRequest(form, symbols);
    if (result.request) onSave(result.request);
    else setInvalid(result.invalid);
  };

  const legFields = (role: "Short" | "Long") => {
    const short = role === "Short";
    const legSymbol = short ? symbols.shortSymbol : symbols.longSymbol;
    const unit = legSymbol ? coinOf(legSymbol) : "";
    const quote = short ? shortBid : longAsk;
    return (
      <div className={`flex gap-1 ${compact ? "flex-col" : "flex-wrap"}`}>
        <Input label={<span style={{ color: roleColor(role) }}>{role} кол-во</span>}
          title={`Размер ноги ${role} в единицах символа биржи${legSymbol ? ` ${legSymbol}` : ""}, как на странице позиции биржи. На OKX — в монетах, а не в контрактах`}
          value={short ? form.shortQuantity : form.longQuantity} onChange={set(short ? "shortQuantity" : "longQuantity")}
          invalid={invalid.includes(short ? "shortQuantity" : "longQuantity")} width="9ch" unit={unit} />
        <Input label="вход" title={`Средняя цена входа ${role} в единицах ${legSymbol ?? "символа биржи"}`}
          value={short ? form.shortEntryPrice : form.longEntryPrice} onChange={set(short ? "shortEntryPrice" : "longEntryPrice")}
          invalid={invalid.includes(short ? "shortEntryPrice" : "longEntryPrice")} width="10ch" unit="$"
          placeholder={quote != null ? price(quote) : undefined} />
      </div>
    );
  };

  return (
    <form className="panel-text" onSubmit={(event) => { event.preventDefault(); submit(); }}>
      <div className={`flex gap-x-3 gap-y-1.5 ${compact ? "flex-col" : "flex-wrap items-center"}`}>
        <Input label="Монета" title="Монета пары, например PEPE" value={form.symbol} onChange={set("symbol")}
          invalid={invalid.includes("symbol")} width="9ch" type="text" list="position-coins" />
        <datalist id="position-coins">
          {coins.map((coin) => <option key={coin} value={coin} />)}
        </datalist>
        <ExchangePicker role="Short" value={form.shortExchange} other={form.longExchange} onChange={set("shortExchange")} />
        <ExchangePicker role="Long" value={form.longExchange} other={form.shortExchange} onChange={set("longExchange")} />
      </div>
      <div className={`mt-1.5 flex gap-x-3 gap-y-1.5 ${compact ? "flex-col" : "flex-wrap items-center"}`}>
        {legFields("Short")}
        {legFields("Long")}
      </div>
      <div className={`mt-1.5 flex gap-x-3 gap-y-1.5 ${compact ? "flex-col" : "flex-wrap items-center"}`}>
        <Input label="Открыта" title="Время входа, по часовому поясу браузера" value={form.openedAt} onChange={set("openedAt")}
          invalid={invalid.includes("openedAt")} width="21ch" type="datetime-local" />
        <Input label="Заметка" title="Необязательная заметка" value={form.note} onChange={set("note")} width={compact ? "18ch" : "24ch"} />
        <div className="flex items-center gap-1.5">
          <button type="submit" className="dashboard-control" disabled={saving || !pair.row}>
            {saving ? "Сохранение…" : "Сохранить"}
          </button>
          <button type="button" className="dashboard-control font-normal" onClick={onCancel}>Отмена</button>
        </div>
      </div>
      <p className="mt-1.5 text-[11px] text-[var(--tg-text-tertiary)]">
        {form.longExchange && form.longExchange === form.shortExchange ? (
          <span className="text-[var(--tg-negative)]">Short и Long должны быть на разных биржах.</span>
        ) : !sides ? (
          "Выберите монету и биржи Short и Long."
        ) : pair.isLoading ? (
          "Ищу пару в котировках…"
        ) : pair.notQuoted ? (
          <span className="text-[var(--tg-negative)]">Пары {symbol} на {form.shortExchange} и {form.longExchange} сейчас нет в котировках.</span>
        ) : (
          <>Символы: {form.shortExchange} {symbols.shortSymbol}, {form.longExchange} {symbols.longSymbol}. Размер и цену входа — как на бирже; подсказка в поле цены — текущая цена входа (bid шорта, ask лонга).</>
        )}
      </p>
      {error && <p className="mt-1 text-[11px] text-[var(--tg-negative)]">{error}</p>}
    </form>
  );
}
