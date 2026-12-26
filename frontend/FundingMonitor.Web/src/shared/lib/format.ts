export const NUMBER_LOCALE = "ru-RU";
export const DECIMAL_SEPARATOR = new Intl.NumberFormat(NUMBER_LOCALE)
  .formatToParts(1.1).find((part) => part.type === "decimal")?.value ?? ".";

type FractionOptions = {
  minimumFractionDigits?: number;
  maximumFractionDigits?: number;
};

export function formatNumber(
  value: number,
  options: FractionOptions = {},
): string {
  return new Intl.NumberFormat(NUMBER_LOCALE, {
    minimumFractionDigits: options.minimumFractionDigits ?? 0,
    maximumFractionDigits: options.maximumFractionDigits ?? 2,
  }).format(value);
}

export function formatPercent(
  value: number,
  options: FractionOptions = {},
): string {
  return `${formatNumber(value, {
    minimumFractionDigits: options.minimumFractionDigits ?? 2,
    maximumFractionDigits: options.maximumFractionDigits ?? 2,
  })}%`;
}
