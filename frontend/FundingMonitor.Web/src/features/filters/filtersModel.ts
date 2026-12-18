/** Filter values as typed and saved: text for numbers, so a half-typed "0," survives a reload. */
export type FilterValues = Record<string, string | boolean | readonly string[]>;

export type NumericUnit = "%" | "$";

/** What a pair tracks, as the API names it; "all" means no filter. */
export type AssetFilter = "all" | "crypto" | "stock" | "commodity" | "other";

/** Segments of the asset type filter, in display order. */
export const ASSET_FILTER_OPTIONS: readonly { value: AssetFilter; label: string; title: string }[] = [
  { value: "all", label: "Все", title: "Все пары" },
  { value: "crypto", label: "Крипта", title: "Криптовалюты и криптоиндексы" },
  { value: "stock", label: "Акции", title: "Акции и ETF: цена и фандинг зависят от часов основного рынка" },
  { value: "commodity", label: "Сырьё", title: "Металлы, нефть, газ" },
  { value: "other", label: "Прочее", title: "Валюты и pre-IPO" },
];

/** A saved value that is not a known segment (an old or edited one) reads as "all". */
export function toAssetFilter(value: unknown): AssetFilter {
  return ASSET_FILTER_OPTIONS.some((option) => option.value === value) ? value as AssetFilter : "all";
}

/** The API parameter: none for "all". */
export function assetTypeParam(value: AssetFilter): string | undefined {
  return value === "all" ? undefined : value;
}

/** A numeric filter chip of a filter bar. */
export type NumericFilterSpec<K extends string = string> = {
  key: K;
  unit: NumericUnit;
  /** Full name, for the tooltip and screen readers. */
  label: string;
  /** Short visible name, e.g. "APR от". */
  prefix: string;
  /** Id of the chip's error text, unique on the page. */
  id: string;
};

const sameType = (value: unknown, fallback: unknown) =>
  Array.isArray(fallback) ? Array.isArray(value) && value.every((item) => typeof item === "string")
    : typeof value === typeof fallback;

/**
 * Saved filters are user data: an object whose known keys hold values of the defaults' types.
 * Missing keys are fine (a filter added later gets its default), unknown keys are ignored.
 */
export function isSavedFilters(value: unknown, defaults: FilterValues) {
  if (!value || typeof value !== "object" || Array.isArray(value)) return false;
  const saved = value as Record<string, unknown>;
  return Object.keys(defaults).every((key) => !(key in saved) || sameType(saved[key], defaults[key]));
}

/** Saved filters with the defaults under them: filters saved before one was added lack its key. */
export function withDefaults<T extends FilterValues>(saved: Partial<T>, defaults: T): T {
  return { ...defaults, ...saved };
}

/** Whether any filter differs from its default; key order and extra saved keys do not matter. */
export function filtersChanged<T extends object>(filters: T, defaults: T) {
  return (Object.keys(defaults) as (keyof T)[]).some((key) =>
    JSON.stringify(filters[key] ?? defaults[key]) !== JSON.stringify(defaults[key]));
}

/**
 * Numbers of the numeric filters; an empty field means no filter (undefined). The filters are
 * valid when every filled field parses.
 */
export function parseNumericFilters<K extends string>(
  filters: Record<K, string>,
  specs: readonly NumericFilterSpec<K>[],
  parse: (unit: NumericUnit, text: string) => number | undefined,
) {
  const values = {} as Record<K, number | undefined>;
  let valid = true;
  for (const { key, unit } of specs) {
    const text = filters[key];
    values[key] = parse(unit, text);
    if (text.trim() && values[key] === undefined) valid = false;
  }
  return { values, valid };
}
