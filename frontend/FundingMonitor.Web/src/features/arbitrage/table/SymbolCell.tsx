import { CoinIcon } from "../../../entities/coin/CoinIcon";
import { coinOf } from "../../../entities/coin/model";
import { CopyText } from "../../../shared/ui/CopyText";
import { morePairsLabel } from "../arbitrageTableModel";
import { toggleFavoriteCoin, toggleHiddenCoin, useFavorites } from "../useCoinLists";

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
      className={`panel-caption rounded px-0.5 leading-none transition-opacity ${starred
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

/** Hides the coin from both tables on every exchange; shown on row hover or focus. */
function HideButton({ coin }: { coin: string }) {
  return (
    <button
      type="button"
      onClick={(e) => {
        e.stopPropagation();
        toggleHiddenCoin(coin);
      }}
      className="rounded p-0.5 text-[var(--tg-text-tertiary)] opacity-0 transition-opacity hover:text-[var(--tg-text)] group-hover:opacity-100 focus-visible:opacity-100"
      aria-label={`Скрыть ${coin}`}
      title="Скрыть монету из таблиц (на всех биржах). Вернуть — «Скрыто N» в строке фильтров"
    >
      <svg className="size-3" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth={2.2} aria-hidden="true">
        <path strokeLinecap="round" strokeLinejoin="round" d="M3 3l18 18M10.6 5.1A9.8 9.8 0 0 1 12 5c5 0 9 4.5 10 7a13 13 0 0 1-2.6 3.7M6.6 6.6C4.4 8 2.8 10.1 2 12c1 2.5 5 7 10 7 1.8 0 3.4-.5 4.8-1.3" />
        <path strokeLinecap="round" strokeLinejoin="round" d="M9.9 9.9a3 3 0 0 0 4.2 4.2" />
      </svg>
    </button>
  );
}

/**
 * Coin icon and name (click copies it) between its favorite star and hide button, and a quiet "+N пары" toggle when
 * the coin has other exchange pairs. The buttons sit outside the centred name, in the cell padding.
 */
export function SymbolCell({ symbol, assetType, otherPairs, expanded, onToggle }: {
  symbol: string;
  assetType?: string | null;
  otherPairs: number;
  expanded: boolean;
  onToggle: () => void;
}) {
  const coin = coinOf(symbol);
  return (
    <div className="flex flex-col items-center justify-center gap-0.5">
      {/*
        The star and the hide button hang in the cell's side padding, so the icon and name get the whole column width.
        A ticker longer than the column (CSOPSAMSUNG2L) ends in "…"; the copy tooltip names it in full.
      */}
      <div className="relative flex w-full items-center justify-center">
        <span className="absolute right-full top-1/2 flex -translate-y-1/2"><FavoriteStar coin={coin} /></span>
        <span className="flex min-w-0 items-center gap-1">
          <CoinIcon coin={coin} assetType={assetType} />
          <CopyText text={coin} className="panel-value min-w-0 truncate" style={{ color: "var(--tg-text)" }}>
            {coin}
          </CopyText>
        </span>
        <span className="absolute left-full top-1/2 flex -translate-y-1/2"><HideButton coin={coin} /></span>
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
    <div className="flex min-w-0 flex-col items-center justify-center">
      <CopyText text={coin} className="panel-caption max-w-full truncate" style={{ color: "var(--tg-text-tertiary)" }}>
        {coin}
      </CopyText>
    </div>
  );
}
