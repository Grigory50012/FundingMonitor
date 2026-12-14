import { useLocalStorage } from "../../shared/hooks/useLocalStorage";
import { isSavedFilters, parseNumericFilters, withDefaults, type FilterValues, type NumericFilterSpec } from "./filtersModel";
import { parseNumeric } from "./numericUnits";

/**
 * Filters of a table tab, saved in the browser under `storageKey`: their values, the numbers of
 * the numeric ones and whether all of them are valid (an invalid one means no request).
 */
export function usePersistedFilters<T extends FilterValues, K extends keyof T & string>(
  storageKey: string,
  defaults: T,
  numeric: readonly NumericFilterSpec<K>[],
) {
  const [saved, setSaved] = useLocalStorage<Partial<T>>(storageKey, defaults, (value) => isSavedFilters(value, defaults));
  const filters = withDefaults(saved, defaults);
  const { values, valid } = parseNumericFilters(filters as unknown as Record<K, string>, numeric, parseNumeric);
  return {
    filters,
    /** Numbers of the numeric filters; undefined when empty or invalid. */
    values,
    valid,
    update: <F extends keyof T>(key: F, value: T[F]) => setSaved({ ...filters, [key]: value }),
    reset: () => setSaved(defaults),
  };
}
