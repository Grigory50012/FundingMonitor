import { formatNumber } from "../../shared/lib/format";

export const money = (value: number) =>
  `${formatNumber(Math.abs(value), { minimumFractionDigits: 2, maximumFractionDigits: 2 })} $`;
export const signedMoney = (value: number) => `${value > 0 ? "+" : value < 0 ? "−" : ""}${money(value)}`;
/** Rounded to cents first, so a near-zero amount is neither green nor red. */
export const moneyTone = (value: number | null) => {
  const cents = value == null ? 0 : Math.round(value * 100);
  return cents > 0 ? "var(--tg-positive)" : cents < 0 ? "var(--tg-negative)" : undefined;
};
export const signedPercent = (value: number, digits = 2) =>
  `${value > 0 ? "+" : value < 0 ? "−" : ""}${formatNumber(Math.abs(value), { minimumFractionDigits: digits, maximumFractionDigits: digits })}%`;
export const roleColor = (role: "Short" | "Long") => role === "Short" ? "var(--tg-negative)" : "var(--tg-positive)";
/** Price as the exchange quotes it: enough significant digits for 0.0000111 and for 46 927.1. */
export const price = (value: number) =>
  formatNumber(value, { maximumFractionDigits: value >= 1000 ? 2 : value >= 1 || value <= 0 ? 4 : Math.min(10, 3 - Math.floor(Math.log10(value))) });
export const quantity = (value: number) => formatNumber(value, { maximumFractionDigits: value < 10 ? 4 : value < 1000 ? 2 : 0 });
export const unitOf = (symbol: string) => symbol.replace(/-USDT$/, "");

const dateTime = new Intl.DateTimeFormat("ru", { day: "2-digit", month: "2-digit", hour: "2-digit", minute: "2-digit" });
const timeOnly = new Intl.DateTimeFormat("ru", { hour: "2-digit", minute: "2-digit" });
export const formatDateTime = (time: number) => dateTime.format(time);
export const formatClock = (time: number) => timeOnly.format(time);
