using System.Text.RegularExpressions;
using FundingMonitor.CoinIcons.CoinMarketCap;
using FundingMonitor.SharedKernel;

namespace FundingMonitor.CoinIcons;

/// <summary>
/// Picks the CoinMarketCap asset of a table coin. One ticker often names several assets (ARC, BAN, BTR), and
/// CoinMarketCap lists TradFi perpetuals as separate "(Derivatives)" or "(Derivative)" entries next to coins with
/// the same ticker (CVX: Convex Finance and Chevron). A crypto coin takes the best-ranked entry that is not a
/// derivative or a tokenized stock. A TradFi coin takes a derivative entry, or else a tokenized stock under the
/// ticker with a token suffix (MPWRX xStock, MELION Ondo); never a plain coin, so a stock does not
/// get a meme coin's icon (XAU by rank is "XAU9999 Meme", not gold).
/// </summary>
internal sealed partial class CoinIconResolver
{
    /// <summary>
    /// Crypto coins CoinMarketCap lists under another ticker, or whose best-ranked entry is another asset:
    /// coin → CoinMarketCap id. Check the icon of a coin on the table before adding it; the id is in the address of
    /// its page image on coinmarketcap.com.
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, int> CryptoOverrides =
        new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["PHAROS"] = 39682, // PROS, Pharos (also PROS: Prosper, Prospective)
            ["CROSS"] = 37166   // ONE, ONEchain: the same price as CROSS on the exchanges, 2026-12-24 ($0.093)
        };

    /// <summary>
    /// TradFi coins CoinMarketCap lists under another ticker: coin → CoinMarketCap id. Korean stocks are listed by
    /// their exchange code (Samsung Electronics is 005930), while the exchanges name them by company.
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, int> TradFiOverrides =
        new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["SAMSUNG"] = 39503, // 005930, Samsung Electronics Co Ltd (Derivatives)
            ["SKHYNIX"] = 39500, // 000660, SK hynix Inc (Derivatives)
            ["HYUNDAI"] = 39573, // 005380, Hyundai Motor Co (Derivatives)
            ["LENOVO"] = 41998   // HK0992, Lenovo Group Ltd (Derivatives)
        };

    private readonly ILookup<string, CoinMarketCapListing> _bySymbol;

    public CoinIconResolver(IEnumerable<CoinMarketCapListing> listings)
    {
        _bySymbol = listings.ToLookup(listing => listing.Symbol.Trim(), StringComparer.OrdinalIgnoreCase);
    }

    public int Count => _bySymbol.Count;

    /// <summary>The asset id for the coin, or null when CoinMarketCap has no fitting entry.</summary>
    public int? Resolve(string coin, AssetType assetType)
    {
        if (assetType.IsTradFi())
            return TradFiOverrides.TryGetValue(coin, out var tradFiId)
                ? tradFiId
                : Best(coin, IsDerivative) ?? TokenizedStockSuffixes
                    .Select(suffix => Best(coin + suffix, IsTokenizedStock))
                    .FirstOrDefault(id => id is not null);

        if (CryptoOverrides.TryGetValue(coin, out var id))
            return id;
        // Exchanges scale cheap coins by a prefix (1000PEPE, 1MBABYDOGE); CoinMarketCap lists the coin itself.
        return Best(coin, IsCoin) ?? (MultiplierPrefix().Match(coin) is { Success: true } match
            ? Best(coin[match.Length..], IsCoin)
            : null);
    }

    private int? Best(string symbol, Func<CoinMarketCapListing, bool> fits) =>
        _bySymbol[symbol].Where(fits)
            .OrderBy(listing => listing.Rank ?? int.MaxValue)
            .ThenBy(listing => listing.Id)
            .Select(listing => (int?)listing.Id)
            .FirstOrDefault();

    /// <summary>
    /// Tickers of tokenized stocks: the stock's own, xStock, Ondo, bStocks. Not Coinbase tokens (FLYc): the one
    /// a table coin needed carried another company's picture (Firefly Aerospace drawn as Fly Leasing, 2026-12-24).
    /// </summary>
    private static readonly string[] TokenizedStockSuffixes = ["", "X", "ON", "B"];

    /// <summary>CoinMarketCap writes both "(Derivatives)" and "(Derivative)" (PFE, MELI, EWZS).</summary>
    private static bool IsDerivative(CoinMarketCapListing listing) =>
        listing.Name.Contains("(Derivative", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// A tokenized stock whose icon is the company's. Robinhood tokens are drawn with Robinhood's own logo
    /// ("Roblox Tokenized Stock (Robinhood)" shows a feather), so they do not count.
    /// </summary>
    private static bool IsTokenizedStock(CoinMarketCapListing listing) =>
        IsTokenized(listing) && !listing.Name.Contains("(Robinhood)", StringComparison.OrdinalIgnoreCase);

    private static bool IsTokenized(CoinMarketCapListing listing) =>
        listing.Name.Contains("tokenized", StringComparison.OrdinalIgnoreCase);

    /// <summary>A coin, tracked by CoinMarketCap: an untracked entry under a live ticker is usually a dead namesake.</summary>
    private static bool IsCoin(CoinMarketCapListing listing) =>
        !listing.Untracked && !IsDerivative(listing) && !IsTokenized(listing);

    [GeneratedRegex("^(1000000|100000|10000|1000|1M)(?=[A-Z])")]
    private static partial Regex MultiplierPrefix();
}
