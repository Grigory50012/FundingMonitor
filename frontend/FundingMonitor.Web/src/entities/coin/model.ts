/** Coin of a symbol: `BTC-USDT` → `BTC`. */
export function coinOf(symbol: string) {
  return symbol.replace(/-USDT$/, "");
}
