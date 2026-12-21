import { CopyText } from "../../../shared/ui/CopyText";
import { morePairsLabel } from "../arbitrageTableModel";
import { coinOf } from "../favoritesModel";
import { toggleFavoriteCoin, useFavorites } from "../useFavorites";

/** Star that marks the coin as a favorite: always shown when starred, otherwise on row hover or focus. */
function FavoriteStar({ coin }: { coin: string }) {
  const starred = useFavorites().includes(coin);
  return (
    <button
      type="button"
      onClick={(e) => {
        // The row itself opens the pair.
        e.stopPropagation();
        toggleFavoriteCoin(coin);
      }}
      className={`panel-caption justify-self-end rounded px-0.5 leading-none transition-opacity ${starred
        ? "text-[var(--accent)]"
        : "text-[var(--tg-text-tertiary)] opacity-0 hover:text-[var(--tg-text)] group-hover:opacity-100 focus-visible:opacity-100"}`}
      aria-pressed={starred}
      aria-label={starred ? `Убрать ${coin} из избранного` : `Добавить ${coin} в избранное`}
      title={starred ? "Убрать из избранного" : "В избранное"}
    >
      {starred ? "★" : "☆"}
    </button>
  );
}

/**
 * Coin name (click copies it) with its favorite star, and a quiet "+N пары" toggle when the coin
 * has other exchange pairs. The star sits in its own column, so the name stays centred.
 */
export function SymbolCell({ symbol, otherPairs, expanded, onToggle }: {
  symbol: string;
  otherPairs: number;
  expanded: boolean;
  onToggle: () => void;
}) {
  const coin = coinOf(symbol);
  return (
    <div className="flex flex-col items-center justify-center gap-0.5">
      <div className="grid w-full grid-cols-[1fr_auto_1fr] items-center gap-1">
        <FavoriteStar coin={coin} />
        <CopyText text={coin} className="panel-value" style={{ color: "var(--tg-text)" }}>
          {coin}
        </CopyText>
      </div>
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
  const coin = coinOf(symbol);
  return (
    <div className="flex flex-col items-center justify-center">
      <CopyText text={coin} className="panel-caption" style={{ color: "var(--tg-text-tertiary)" }}>
        {coin}
      </CopyText>
    </div>
  );
}
