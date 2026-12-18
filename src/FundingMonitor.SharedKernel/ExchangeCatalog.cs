namespace FundingMonitor.SharedKernel;

public static class ExchangeCatalog
{
    private static readonly ExchangeDefinition[] Definitions =
    [
        new(new ExchangeId("Binance"), "USDT", FormatCompactSymbol, "https://www.binance.com/en/futures/")
        {
            CoinAliases = new Dictionary<string, (string, int)>
            {
                // CAT on Binance is Caterpillar stock: the meme coin keeps its full name, so the two
                // never share a coin name on the same exchanges.
                ["1000CAT"] = ("1000CAT", 1),
                ["BEAMX"] = ("BEAM", 1),
                ["DATAIP"] = ("DATA", 1), // Data Network, formerly Story (IP).
                ["LUNA2"] = ("LUNA", 1),
                ["RAYSOL"] = ("RAY", 1)
            }
        },
        new(new ExchangeId("Bybit"), "USDT", FormatCompactSymbol, "https://www.bybit.com/trade/usdt/")
        {
            // Bybit lists some stocks as AMDSTOCK, CATSTOCK; other exchanges as AMD, CAT.
            // The suffix is dropped only from a symbol Bybit labels a stock.
            StockSuffix = "STOCK",
            CoinAliases = new Dictionary<string, (string, int)>
            {
                ["1000CAT"] = ("1000CAT", 1),
                ["1000NEIROCTO"] = ("NEIRO", 1_000),
                ["BROCCOLI"] = ("BROCCOLI714", 1),
                ["GIGADEVICE"] = ("GIGADEV", 1),
                ["LUNA2"] = ("LUNA", 1),
                ["NESA"] = ("NES", 1),
                ["NOKIA"] = ("NOK", 1),
                ["PLAYSOUT"] = ("PLAY", 1),
                ["PUMPFUN"] = ("PUMP", 1),
                ["RAYDIUM"] = ("RAY", 1),
                ["SHIB1000"] = ("SHIB", 1_000),
                ["SKYAI1"] = ("SKYAI", 1),
                ["SOLAYER"] = ("LAYER", 1)
            }
        },
        new(new ExchangeId("OKX"), "-USDT-SWAP", symbol => $"{symbol.Value}-SWAP",
            "https://www.okx.com/en/trade-swap/", LowercaseTradeSymbol: true)
        {
            CoinAliases = new Dictionary<string, (string, int)>
            {
                ["ANTHROPIC"] = ("ANT", 1),
                ["QNT"] = ("QNTX", 1), // The stock; Quant is QUANT on OKX and QNT elsewhere.
                ["QUANT"] = ("QNT", 1)
            }
        }
    ];

    internal static IReadOnlyList<ExchangeId> Supported { get; } =
        Array.AsReadOnly(Definitions.Select(definition => definition.Id).ToArray());

    public static bool IsValidSymbol(ExchangeId exchange, string exchangeSymbol) =>
        Find(exchange) is { } definition &&
        exchangeSymbol.EndsWith(definition.SymbolSuffix, StringComparison.OrdinalIgnoreCase);

    public static Symbol NormalizeSymbol(ExchangeId exchange, string exchangeSymbol)
    {
        var definition = Find(exchange);
        if (definition is null || !exchangeSymbol.EndsWith(definition.SymbolSuffix, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException(
                $"Unknown {exchange} symbol format: {exchangeSymbol}", nameof(exchangeSymbol));

        return Symbol.Create($"{exchangeSymbol[..^definition.SymbolSuffix.Length]}-USDT");
    }

    public static string FormatSymbol(ExchangeId exchange, Symbol symbol) =>
        Find(exchange) is { } definition
            ? definition.FormatSymbol(symbol)
            : throw new ArgumentException($"Unsupported exchange '{exchange}'.", nameof(exchange));

    public static string GetTradeUrl(ExchangeId exchange, Symbol symbol)
    {
        var definition = Find(exchange);
        if (definition is null)
            return string.Empty;

        var tradeSymbol = definition.FormatSymbol(symbol);
        return definition.TradeUrlPrefix +
            (definition.LowercaseTradeSymbol ? tradeSymbol.ToLowerInvariant() : tradeSymbol);
    }

    // Longest first, so 10000SATS is not read as 1000 of "0SATS".
    private static readonly (string Prefix, int Multiplier)[] MultiplierPrefixes =
        [("1000000", 1_000_000), ("100000", 100_000), ("10000", 10_000), ("1000", 1_000), ("1M", 1_000_000)];

    /// <summary>
    /// The asset an exchange symbol stands for, the same on every exchange, and how many units of it
    /// one unit of the symbol is. Exchanges name one asset differently: cheap coins are listed per
    /// thousand or million (Binance 1000PEPE, Bybit 10000SATS and SHIB1000, Binance 1MBABYDOGE; OKX PEPE),
    /// some tickers differ (Bybit PUMPFUN, OKX ANTHROPIC), Bybit adds STOCK to some stocks. Checked against
    /// all listings of 2026-12-08; a missing alias only leaves a pair out, it never pairs two assets.
    /// The asset type is the exchange's label of the symbol: a STOCK suffix counts only on a stock, and
    /// multiplier prefixes only on crypto.
    /// </summary>
    public static (Symbol Coin, int Multiplier) ResolveCoin(ExchangeId exchange, Symbol symbol, AssetType assetType)
    {
        var separator = symbol.Value.IndexOf('-');
        var baseAsset = symbol.Value[..separator];
        var quote = symbol.Value[separator..];
        var definition = Find(exchange);

        if (definition?.CoinAliases.TryGetValue(baseAsset, out var alias) == true)
            return (Symbol.Create(alias.Coin + quote), alias.Multiplier);

        if (assetType == AssetType.Stock && definition?.StockSuffix is { } suffix &&
            baseAsset.Length > suffix.Length && baseAsset.EndsWith(suffix, StringComparison.Ordinal))
            return (Symbol.Create(baseAsset[..^suffix.Length] + quote), 1);

        if (assetType.IsTradFi())
            return (symbol, 1);

        // The prefix counts only when a letter follows it: 1INCH is a coin of its own.
        foreach (var (prefix, multiplier) in MultiplierPrefixes)
        {
            if (baseAsset.Length > prefix.Length && baseAsset.StartsWith(prefix, StringComparison.Ordinal) &&
                char.IsAsciiLetter(baseAsset[prefix.Length]))
                return (Symbol.Create(symbol.Value[prefix.Length..]), multiplier);
        }

        return (symbol, 1);
    }

    private static ExchangeDefinition? Find(ExchangeId exchange) =>
        Definitions.FirstOrDefault(definition => definition.Id == exchange);

    private static string FormatCompactSymbol(Symbol symbol) =>
        symbol.Value.Replace("-", string.Empty, StringComparison.Ordinal);

    private sealed record ExchangeDefinition(
        ExchangeId Id,
        string SymbolSuffix,
        Func<Symbol, string> FormatSymbol,
        string TradeUrlPrefix,
        bool LowercaseTradeSymbol = false)
    {
        /// <summary>Base asset on the exchange → the asset's common name and units per symbol unit.</summary>
        public IReadOnlyDictionary<string, (string Coin, int Multiplier)> CoinAliases { get; init; } =
            new Dictionary<string, (string, int)>();

        public string? StockSuffix { get; init; }
    }
}
