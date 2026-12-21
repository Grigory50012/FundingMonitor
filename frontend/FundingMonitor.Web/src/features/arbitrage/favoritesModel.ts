/** Coin of a table row: `BTC-USDT` → `BTC`. Favorites are kept by coin, on every exchange pair. */
export function coinOf(symbol: string) {
  return symbol.replace(/-USDT$/, "");
}

/** Saved favorites: a list of distinct coin names; anything else reads as none. */
export function parseFavorites(raw: string | null): readonly string[] {
  if (raw == null) return [];
  try {
    const value: unknown = JSON.parse(raw);
    if (!Array.isArray(value)) return [];
    return Array.from(new Set(value.filter((item): item is string => typeof item === "string" && item.length > 0)));
  } catch {
    return [];
  }
}

export function toggleFavorite(favorites: readonly string[], coin: string): readonly string[] {
  return favorites.includes(coin) ? favorites.filter((item) => item !== coin) : [...favorites, coin].sort();
}

/** Rows of favorite coins when `only` is on; otherwise the rows as they are. */
export function filterFavorites<T extends { symbol: string }>(rows: T[], favorites: readonly string[], only: boolean): T[] {
  if (!only) return rows;
  const set = new Set(favorites);
  return rows.filter((row) => set.has(coinOf(row.symbol)));
}
