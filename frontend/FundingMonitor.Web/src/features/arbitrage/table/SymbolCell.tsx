import { CopyText } from "../../../shared/ui/CopyText";
import { morePairsLabel } from "../arbitrageTableModel";

/** Coin name (click copies it), and a quiet "+N пары" toggle when the coin has other exchange pairs. */
export function SymbolCell({ symbol, otherPairs, expanded, onToggle }: {
  symbol: string;
  otherPairs: number;
  expanded: boolean;
  onToggle: () => void;
}) {
  const coin = symbol.replace("-USDT", "");
  return (
    <div className="flex flex-col items-center justify-center gap-0.5">
      <CopyText text={coin} className="panel-value" style={{ color: "var(--tg-text)" }}>
        {coin}
      </CopyText>
      {otherPairs > 0 && (
        <button
          type="button"
          onClick={(e) => {
            // The row itself opens the pair.
            e.stopPropagation();
            onToggle();
          }}
          className="panel-caption rounded px-1.5 py-0.5 whitespace-nowrap text-[var(--tg-text-secondary)] hover:text-[var(--tg-text)] hover:bg-[var(--tg-bg-tertiary)]"
          aria-expanded={expanded}
          title={expanded ? "Скрыть другие пары этой монеты" : "Другие пары бирж для этой монеты"}
        >
          {expanded ? "скрыть" : morePairsLabel(otherPairs)}
        </button>
      )}
    </div>
  );
}

/** Coin of another pair in an expanded group: quiet, so the first pair still leads. */
export function GroupMemberSymbol({ symbol }: { symbol: string }) {
  const coin = symbol.replace("-USDT", "");
  return (
    <div className="flex flex-col items-center justify-center">
      <CopyText text={coin} className="panel-caption" style={{ color: "var(--tg-text-tertiary)" }}>
        {coin}
      </CopyText>
    </div>
  );
}
