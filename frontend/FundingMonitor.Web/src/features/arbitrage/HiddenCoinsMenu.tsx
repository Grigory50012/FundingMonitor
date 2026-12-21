import { useCallback, useRef, useState } from "react";
import { useDismiss } from "../../shared/hooks/useDismiss";
import { showAllCoins, toggleHiddenCoin, useHiddenCoins } from "./useCoinLists";

/**
 * «Скрыто N» in the filter row, shown only while some coin is hidden: its dropdown lists the hidden
 * coins, and a click shows a coin again. Hidden coins stay out of both tabs until then.
 */
export function HiddenCoinsMenu() {
  const hidden = useHiddenCoins();
  const [open, setOpen] = useState(false);
  const ref = useRef<HTMLDivElement>(null);
  const close = useCallback(() => setOpen(false), []);
  useDismiss(ref, open, close);
  if (hidden.length === 0) return null;

  return (
    <div className="relative" ref={ref}>
      <button type="button" className="dashboard-control text-[var(--tg-text-secondary)]" aria-haspopup="true" aria-expanded={open}
        title="Монеты, скрытые из таблиц на всех биржах и обеих вкладках" onClick={() => setOpen(!open)}>
        <span className="whitespace-nowrap tabular-nums">Скрыто {hidden.length}</span>
        <svg className={`size-3 shrink-0 opacity-60 transition-transform ${open ? "rotate-180" : ""}`} viewBox="0 0 24 24" fill="none"
          stroke="currentColor" strokeWidth={2.6} aria-hidden="true">
          <path strokeLinecap="round" strokeLinejoin="round" d="m6 9 6 6 6-6" />
        </svg>
      </button>

      {open && (
        <div className="popover min-w-44">
          {hidden.map((coin) => (
            <button key={coin} type="button" className="popover-item" title={`Вернуть ${coin} в таблицы`}
              onClick={() => toggleHiddenCoin(coin)}>
              <span className="truncate">{coin}</span>
              <span className="ml-auto panel-caption text-[var(--tg-text-tertiary)]">вернуть</span>
            </button>
          ))}
          {hidden.length > 1 && <>
            <div className="mx-1 my-1 h-px bg-[var(--tg-border)]" />
            <button type="button" className="popover-item text-[var(--tg-text-secondary)]" onClick={() => { showAllCoins(); close(); }}>
              Показать все
            </button>
          </>}
        </div>
      )}
    </div>
  );
}
