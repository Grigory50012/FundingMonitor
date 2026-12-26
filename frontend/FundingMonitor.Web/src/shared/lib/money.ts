import { formatNumber } from "./format";

export const money = (value: number) =>
  `${formatNumber(Math.abs(value), { minimumFractionDigits: 2, maximumFractionDigits: 2 })} $`;
export const signedMoney = (value: number) => `${value > 0 ? "+" : value < 0 ? "−" : ""}${money(value)}`;
/** Rounded to cents first, so a near-zero amount is neither green nor red. */
export const moneyTone = (value: number | null) => {
  const cents = value == null ? 0 : Math.round(value * 100);
  return cents > 0 ? "var(--tg-positive)" : cents < 0 ? "var(--tg-negative)" : undefined;
};
