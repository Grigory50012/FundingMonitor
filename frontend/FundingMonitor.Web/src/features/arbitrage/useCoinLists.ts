import { useMemo } from "react";
import { STORAGE_KEYS } from "../../config/storageKeys";
import { createStoredValue } from "../../shared/hooks/storedValue";
import { filterCoins, parseCoinList, toggleCoin } from "./coinListsModel";

// One list each for both tabs and every page; kept in the browser (no user accounts yet).
const favorites = createStoredValue(STORAGE_KEYS.favoriteCoins, parseCoinList);
const hidden = createStoredValue(STORAGE_KEYS.hiddenCoins, parseCoinList);

/** Favorite coins, sorted. */
export const useFavorites: () => readonly string[] = favorites.use;

export function toggleFavoriteCoin(coin: string) {
  favorites.set(toggleCoin(favorites.get(), coin));
}

/** Coins hidden from the arbitrage tables, sorted. */
export const useHiddenCoins: () => readonly string[] = hidden.use;

/** Hides the coin, or shows it again when it is hidden. */
export function toggleHiddenCoin(coin: string) {
  hidden.set(toggleCoin(hidden.get(), coin));
}

export function showAllCoins() {
  hidden.set([]);
}

/** Rows of a table tab without hidden coins, and only favorite coins when `favoritesOnly` is on. */
export function useVisibleRows<T extends { symbol: string }>(rows: T[], favoritesOnly: boolean): T[] {
  const favoriteCoins = useFavorites();
  const hiddenCoins = useHiddenCoins();
  return useMemo(() => filterCoins(rows, { favorites: favoriteCoins, hidden: hiddenCoins, favoritesOnly }),
    [rows, favoriteCoins, hiddenCoins, favoritesOnly]);
}
