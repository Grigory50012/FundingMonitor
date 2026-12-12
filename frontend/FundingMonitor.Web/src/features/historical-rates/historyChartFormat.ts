import { formatPercent } from "../../shared/lib/format";

const hourFormatter = new Intl.DateTimeFormat("ru", { hour: "2-digit", minute: "2-digit" });
const dayFormatter = new Intl.DateTimeFormat("ru", { day: "numeric", month: "short" });

/** "14:00". */
export function formatHour(ts: number | Date) {
  return hourFormatter.format(ts);
}

/** "12 дек", without the dot of a short month name. */
export function formatDay(ts: number | Date) {
  return dayFormatter.format(ts).replace(/\.$/, "");
}

export function formatHoverPercent(value: number, digits: number) {
  return formatPercent(value, {
    minimumFractionDigits: digits,
    maximumFractionDigits: digits,
  }).replace("-", "−");
}

export function formatApr(value: number) {
  return formatHoverPercent(value, Math.abs(value) > 1000 ? 0 : 2);
}

export function formatSigned(value: number) {
  return `${value > 0 ? "+" : ""}${formatApr(value)}`;
}

export function signColor(value: number | null | undefined) {
  return value == null || value === 0 ? "var(--tg-text-secondary)"
    : value > 0 ? "var(--tg-positive)" : "var(--tg-negative)";
}
