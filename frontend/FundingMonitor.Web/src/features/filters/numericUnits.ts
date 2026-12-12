import { parsePercent } from "../../shared/lib/percent";
import { parseUsdAmount } from "../../shared/lib/usdAmount";
import type { NumericUnit } from "./filtersModel";

/** How a numeric filter of each unit is read, and what to say when it cannot be. */
export const NUMERIC_UNITS: Record<NumericUnit, { parse: (text: string) => number | undefined; error: string }> = {
  "%": { parse: parsePercent, error: "Введите число от 0" },
  "$": { parse: parseUsdAmount, error: "Введите сумму, например 500K или 1,5M" },
};

export function parseNumeric(unit: NumericUnit, text: string) {
  return NUMERIC_UNITS[unit].parse(text);
}
