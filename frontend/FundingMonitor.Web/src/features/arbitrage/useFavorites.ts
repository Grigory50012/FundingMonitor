import { STORAGE_KEYS } from "../../config/storageKeys";
import { createStoredValue } from "../../shared/hooks/storedValue";
import { parseFavorites, toggleFavorite } from "./favoritesModel";

// One list for both tabs and every page; kept in the browser (no user accounts yet).
const favorites = createStoredValue(STORAGE_KEYS.favoriteCoins, parseFavorites);

/** Favorite coins, sorted. */
export const useFavorites: () => readonly string[] = favorites.use;

export function toggleFavoriteCoin(coin: string) {
  favorites.set(toggleFavorite(favorites.get(), coin));
}
