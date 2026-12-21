// Lists of coins the user keeps in the browser: favorites and hidden (blacklisted) coins.
// Both are kept by coin, so they cover every exchange pair of the coin on both tabs.

/** Coin of a table row: `BTC-USDT` → `BTC`. */
export function coinOf(symbol: string) {
  return symbol.replace(/-USDT$/, "");
}

/** A saved list: distinct coin names; anything else reads as an empty list. */
export function parseCoinList(raw: string | null): readonly string[] {
  if (raw == null) return [];
  try {
    const value: unknown = JSON.parse(raw);
    if (!Array.isArray(value)) return [];
    return Array.from(new Set(value.filter((item): item is string => typeof item === "string" && item.length > 0)));
  } catch {
    return [];
  }
}

/** Adds the coin in order, or removes it when it is already listed. */
export function toggleCoin(list: readonly string[], coin: string): readonly string[] {
  return list.includes(coin) ? list.filter((item) => item !== coin) : [...list, coin].sort();
}

/**
 * Rows the table shows: without hidden coins, and only favorite coins when `favoritesOnly` is on.
 * Returns the rows as they are when neither narrows them.
 */
export function filterCoins<T extends { symbol: string }>(rows: T[], { favorites, hidden, favoritesOnly }: {
  favorites: readonly string[];
  hidden: readonly string[];
  favoritesOnly: boolean;
}): T[] {
  if (!favoritesOnly && hidden.length === 0) return rows;
  const favoriteSet = new Set(favorites);
  const hiddenSet = new Set(hidden);
  return rows.filter((row) => {
    const coin = coinOf(row.symbol);
    return !hiddenSet.has(coin) && (!favoritesOnly || favoriteSet.has(coin));
  });
}
