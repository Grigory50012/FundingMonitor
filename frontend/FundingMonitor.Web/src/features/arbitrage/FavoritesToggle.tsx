import { useFavorites } from "./useFavorites";

/** «★ Избранное» filter toggle; shown once some coin is starred, or while the filter is on. */
export function FavoritesToggle({ value, onChange }: { value: boolean; onChange: (value: boolean) => void }) {
  const favorites = useFavorites();
  if (favorites.length === 0 && !value) return null;
  return (
    <button
      type="button"
      className="dashboard-control"
      aria-pressed={value}
      title={`Только избранные монеты (${favorites.length}): отметьте монету звёздочкой у символа`}
      onClick={() => onChange(!value)}
    >
      ★ Избранное
    </button>
  );
}
