namespace FundingMonitor.CoinIcons.CoinMarketCap;

/// <summary>
/// An entry of the CoinMarketCap map: one asset under its ticker. Rank is null for unranked assets. Untracked
/// entries ("Price not tracked" on the site) include many TradFi perpetuals (Cognex Corp (Derivatives)) but also
/// dead coins that share live tickers (CrossPad under CROSS).
/// </summary>
internal sealed record CoinMarketCapListing(int Id, string Symbol, string Name, int? Rank, bool Untracked = false);
