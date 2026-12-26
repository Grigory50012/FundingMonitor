import { formatNumber } from "../../shared/lib/format";

export const signedPercent = (value: number, digits = 2) =>
  `${value > 0 ? "+" : value < 0 ? "−" : ""}${formatNumber(Math.abs(value), { minimumFractionDigits: digits, maximumFractionDigits: digits })}%`;
/** Price as the exchange quotes it: enough significant digits for 0.0000111 and for 46 927.1. */
export const price = (value: number) =>
  formatNumber(value, { maximumFractionDigits: value >= 1000 ? 2 : value >= 1 || value <= 0 ? 4 : Math.min(10, 3 - Math.floor(Math.log10(value))) });
export const quantity = (value: number) => formatNumber(value, { maximumFractionDigits: value < 10 ? 4 : value < 1000 ? 2 : 0 });

const dateTime = new Intl.DateTimeFormat("ru", { day: "2-digit", month: "2-digit", hour: "2-digit", minute: "2-digit" });
const timeOnly = new Intl.DateTimeFormat("ru", { hour: "2-digit", minute: "2-digit" });
export const formatDateTime = (time: number) => dateTime.format(time);
export const formatClock = (time: number) => timeOnly.format(time);
