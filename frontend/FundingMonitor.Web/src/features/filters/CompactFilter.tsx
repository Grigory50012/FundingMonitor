import React, { useEffect, useMemo, useRef, useState } from "react";
import { EXCHANGES } from "../../entities/exchange/model";
import type { ExchangeType } from "../../types";

export interface CompactFilterProps {
  selectedExchanges: ExchangeType[];
  onExchangesChange: (exchanges: ExchangeType[]) => void;
  selectedSymbol: string;
  onSymbolChange: (symbol: string) => void;
  availableSymbols: string[];
}

const icon = "size-3.5 shrink-0";

/** Closes a dropdown on a click outside it or on Escape. */
function useDismiss(ref: React.RefObject<HTMLElement | null>, open: boolean, close: () => void) {
  useEffect(() => {
    if (!open) return;
    const onPointer = (event: MouseEvent) => {
      if (ref.current && !ref.current.contains(event.target as Node)) close();
    };
    const onKey = (event: KeyboardEvent) => {
      if (event.key === "Escape") close();
    };
    document.addEventListener("mousedown", onPointer);
    document.addEventListener("keydown", onKey);
    return () => {
      document.removeEventListener("mousedown", onPointer);
      document.removeEventListener("keydown", onKey);
    };
  }, [ref, open, close]);
}

/** Symbols containing the query: exact match first, then prefix, then shorter. */
function matchSymbols(symbols: string[], query: string) {
  const q = query.trim().toLowerCase();
  if (!q) return [];
  const rank = (symbol: string) => {
    const target = symbol.toLowerCase();
    return target === q ? 0 : target.startsWith(q) ? 1 : 2;
  };
  return symbols
    .filter((symbol) => symbol.toLowerCase().includes(q))
    .sort((a, b) => rank(a) - rank(b) || a.length - b.length || a.localeCompare(b))
    .slice(0, 50);
}

function SymbolSearch({ value, onChange, symbols }: { value: string; onChange: (symbol: string) => void; symbols: string[] }) {
  const [input, setInput] = useState(value);
  const [open, setOpen] = useState(false);
  const [highlighted, setHighlighted] = useState(0);
  const ref = useRef<HTMLDivElement>(null);
  const close = React.useCallback(() => setOpen(false), []);
  useDismiss(ref, open, close);

  useEffect(() => setInput(value), [value]);
  const matches = useMemo(() => matchSymbols(symbols, input), [symbols, input]);

  const commit = (symbol: string) => {
    setInput(symbol.trim());
    onChange(symbol.trim());
    setOpen(false);
  };

  return (
    <div className="relative" ref={ref}>
      <label className="dashboard-control w-40" data-active={!!value && input === value}>
        <svg className={`${icon} opacity-60`} viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth={2.2} aria-hidden="true">
          <circle cx="11" cy="11" r="6.5" />
          <path strokeLinecap="round" d="m16 16 4 4" />
        </svg>
        <input
          type="text"
          value={input}
          aria-label="Монета"
          role="combobox"
          aria-expanded={open && matches.length > 0}
          aria-controls="symbol-suggestions"
          autoComplete="off"
          spellCheck={false}
          placeholder="Монета"
          className="h-full min-w-0 flex-1 bg-transparent uppercase outline-none placeholder:normal-case placeholder:text-[var(--tg-hint)]"
          onFocus={() => setOpen(true)}
          onChange={(event) => {
            setInput(event.target.value);
            setHighlighted(0);
            setOpen(true);
          }}
          onKeyDown={(event) => {
            if (event.key === "ArrowDown" || event.key === "ArrowUp") {
              event.preventDefault();
              const step = event.key === "ArrowDown" ? 1 : -1;
              setHighlighted((index) => Math.min(Math.max(index + step, 0), Math.max(matches.length - 1, 0)));
            } else if (event.key === "Enter") {
              commit(open && matches[highlighted] ? matches[highlighted] : input);
            }
          }}
        />
        {input && (
          <button type="button" aria-label="Очистить" title="Очистить" onClick={() => commit("")}
            className="-mr-1 flex size-5 shrink-0 items-center justify-center rounded-full opacity-60 hover:opacity-100">
            <svg className="size-3" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth={2.6} aria-hidden="true">
              <path strokeLinecap="round" d="M6 18 18 6M6 6l12 12" />
            </svg>
          </button>
        )}
      </label>

      {open && matches.length > 0 && (
        <div id="symbol-suggestions" role="listbox" className="popover w-40">
          {matches.map((symbol, index) => (
            <button key={symbol} type="button" role="option" aria-selected={symbol === value}
              className="popover-item" data-highlighted={index === highlighted}
              onMouseEnter={() => setHighlighted(index)} onClick={() => commit(symbol)}>
              <span className="truncate">{symbol}</span>
              {symbol === value && <Check />}
            </button>
          ))}
        </div>
      )}
    </div>
  );
}

const Check = () => (
  <svg className={`${icon} ml-auto text-[var(--accent)]`} viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth={2.6} aria-hidden="true">
    <path strokeLinecap="round" strokeLinejoin="round" d="m5 12.5 4.5 4.5L19 7.5" />
  </svg>
);

function ExchangeSelect({ selected, onChange }: { selected: ExchangeType[]; onChange: (exchanges: ExchangeType[]) => void }) {
  const [open, setOpen] = useState(false);
  const ref = useRef<HTMLDivElement>(null);
  const close = React.useCallback(() => setOpen(false), []);
  useDismiss(ref, open, close);

  // Older saved filters may list every exchange: that is no filter, so "Сбросить" should not show.
  useEffect(() => {
    if (selected.length === EXCHANGES.length) onChange([]);
  }, [selected.length, onChange]);

  // None or all selected means no filter.
  const active = selected.length > 0 && selected.length < EXCHANGES.length;
  const label = active ? EXCHANGES.filter((exchange) => selected.includes(exchange)).join(", ") : "Все биржи";
  // Without a filter every exchange is shown as checked; unchecking one narrows the list.
  // A list that becomes all or nothing is stored as no filter.
  const checked = active ? selected : EXCHANGES;
  const toggle = (exchange: ExchangeType) => {
    const next = checked.includes(exchange) ? checked.filter((item) => item !== exchange) : [...checked, exchange];
    onChange(next.length === 0 || next.length === EXCHANGES.length ? [] : next);
  };

  return (
    <div className="relative" ref={ref}>
      <button type="button" className="dashboard-control" data-active={active} aria-haspopup="true" aria-expanded={open}
        title="Биржи, на которых должны быть обе ноги пары" onClick={() => setOpen(!open)}>
        <span className="whitespace-nowrap">{label}</span>
        <svg className={`size-3 shrink-0 opacity-60 transition-transform ${open ? "rotate-180" : ""}`} viewBox="0 0 24 24" fill="none"
          stroke="currentColor" strokeWidth={2.6} aria-hidden="true">
          <path strokeLinecap="round" strokeLinejoin="round" d="m6 9 6 6 6-6" />
        </svg>
      </button>

      {open && (
        <div className="popover w-44">
          {EXCHANGES.map((exchange) => (
            <button key={exchange} type="button" role="menuitemcheckbox" aria-checked={checked.includes(exchange)}
              className="popover-item" onClick={() => toggle(exchange)}>
              {exchange}
              {checked.includes(exchange) && <Check />}
            </button>
          ))}
          {active && <>
            <div className="mx-1 my-1 h-px bg-[var(--tg-border)]" />
            <button type="button" className="popover-item text-[var(--tg-text-secondary)]" onClick={() => onChange([])}>
              Все биржи
            </button>
          </>}
        </div>
      )}
    </div>
  );
}

/** Coin search and exchange choice, in the style of the other dashboard filters. */
export const CompactFilter: React.FC<CompactFilterProps> = ({
  selectedExchanges,
  onExchangesChange,
  selectedSymbol,
  onSymbolChange,
  availableSymbols,
}) => (
  <>
    <SymbolSearch value={selectedSymbol ?? ""} onChange={onSymbolChange} symbols={availableSymbols} />
    <ExchangeSelect selected={selectedExchanges} onChange={onExchangesChange} />
  </>
);
