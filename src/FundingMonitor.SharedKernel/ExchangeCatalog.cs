namespace FundingMonitor.SharedKernel;

public static class ExchangeCatalog
{
    private static readonly ExchangeDefinition[] Definitions =
    [
        new(new ExchangeId("Binance"), "USDT", FormatCompactSymbol, "https://www.binance.com/en/futures/"),
        new(new ExchangeId("Bybit"), "USDT", FormatCompactSymbol, "https://www.bybit.com/trade/usdt/"),
        new(new ExchangeId("OKX"), "-USDT-SWAP", symbol => $"{symbol.Value}-SWAP",
            "https://www.okx.com/en/trade-swap/", LowercaseTradeSymbol: true)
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

    private static ExchangeDefinition? Find(ExchangeId exchange) =>
        Definitions.FirstOrDefault(definition => definition.Id == exchange);

    private static string FormatCompactSymbol(Symbol symbol) =>
        symbol.Value.Replace("-", string.Empty, StringComparison.Ordinal);

    private sealed record ExchangeDefinition(
        ExchangeId Id,
        string SymbolSuffix,
        Func<Symbol, string> FormatSymbol,
        string TradeUrlPrefix,
        bool LowercaseTradeSymbol = false);
}
