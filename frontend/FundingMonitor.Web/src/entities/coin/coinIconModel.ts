// Coin icons: the API serves them from CoinMarketCap through a disk cache (module CoinIcons).

/**
 * Address of the coin's icon. TradFi pairs pass their asset type, so a stock or commodity gets its own icon
 * rather than a coin's with the same ticker (CVX: Chevron, not Convex). Crypto is the API default.
 */
export function coinIconUrl(coin: string, assetType?: string | null): string {
  const path = `/api/v1/Coins/${encodeURIComponent(coin)}/icon`;
  return assetType && assetType !== "crypto" ? `${path}?assetType=${encodeURIComponent(assetType)}` : path;
}

/** Letter of the placeholder circle: the first letter, skipping an exchange multiplier (1000PEPE → P). */
export function coinInitial(coin: string): string {
  const letter = coin.match(/[A-Za-z]/)?.[0] ?? coin.charAt(0);
  return letter.toUpperCase();
}

export type IconState = "loading" | "loaded" | "missing";

/**
 * What the page already knows about each icon address. The table re-renders every few seconds and pages
 * remount rows: a known icon then shows at once, and a missing one is not asked for again.
 */
const iconStates = new Map<string, IconState>();

export function iconState(url: string): IconState {
  return iconStates.get(url) ?? "loading";
}

export function rememberIconState(url: string, state: Exclude<IconState, "loading">): void {
  iconStates.set(url, state);
}
