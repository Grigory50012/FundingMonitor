// Every browser storage key of the app. The values are what users already have saved:
// renaming one resets that setting for everyone.
export const STORAGE_KEYS = {
  /** Pair last opened from the table, highlighted on return (sessionStorage). */
  lastPair: "fundingMonitor.lastPair",
  /** Table scroll per tab, `<prefix>.funding` / `<prefix>.futures` (sessionStorage). */
  arbitrageScrollPrefix: "fundingMonitor.arbitrageScroll",
  arbitrageFilters: "fundingMonitor.arbitrageFilters",
  /** Coins starred in the arbitrage tables, shared by both tabs. */
  favoriteCoins: "fundingMonitor.favoriteCoins",
  /** Coins hidden from the arbitrage tables (blacklist), shared by both tabs. */
  hiddenCoins: "fundingMonitor.hiddenCoins",
  /** Auto-refresh interval of live pages, ms; shared by every page. */
  refreshInterval: "fundingMonitor.refreshInterval",
  /** Entry terminal on the pair page: open or collapsed, leg size, taker fees per exchange, leverage, risk section expanded. */
  terminalOpen: "fundingMonitor.terminalOpen",
  terminalSize: "fundingMonitor.terminalSize",
  terminalFees: "fundingMonitor.terminalFees",
  terminalLeverage: "fundingMonitor.terminalLeverage",
  terminalRiskOpen: "fundingMonitor.terminalRiskOpen",
  /** Exit terminal on the position page: open or collapsed. */
  exitTerminalOpen: "fundingMonitor.exitTerminalOpen",
  historyViewMode: "fundingMonitor.historyViewMode",
  /** Position page: the history chart starts at the entry instead of the chosen period. */
  historyFromEntry: "fundingMonitor.historyFromEntry",
  timeRange: "fundingMonitor.timeRange",
  arbitrageSort: "fundingMonitor.arbitrageSort",
  arbitragePage: "fundingMonitor.arbitragePage",
  arbitragePageSize: "fundingMonitor.arbitragePageSize",
  futuresFilters: "arbitrage.futures.filters",
  futuresSort: "arbitrage.futures.tableSort",
  futuresPage: "arbitrage.futures.page",
  futuresPageSize: "arbitrage.futures.pageSize",
  /** Removed at startup: the pair moved to the address (ADR 0017). */
  legacyMainFilters: "fundingMonitor.mainFilters",
} as const;
