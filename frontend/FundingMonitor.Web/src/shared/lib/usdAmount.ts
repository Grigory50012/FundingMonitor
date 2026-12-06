const MULTIPLIERS: Record<string, number> = { "": 1, k: 1e3, к: 1e3, m: 1e6, м: 1e6, b: 1e9, млрд: 1e9 };

/**
 * USD amount typed by the user: "1000000", "500k", "1,5M", "$2m", "1 000 000".
 * Latin and Cyrillic suffixes (k/к, m/м, b/млрд). Undefined when it is not a non-negative amount.
 */
export function parseUsdAmount(value: string): number | undefined {
  const compact = value.trim().toLowerCase().replace(/^\$/, "").replace(/\s+/g, "");
  const match = /^(\d+(?:[.,]\d*)?|[.,]\d+)(k|к|m|м|b|млрд)?$/.exec(compact);
  if (!match) return undefined;
  const amount = Number(match[1].replace(",", ".")) * MULTIPLIERS[match[2] ?? ""];
  return Number.isFinite(amount) ? amount : undefined;
}
