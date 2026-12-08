namespace FundingMonitor.SharedKernel;

public readonly record struct ExchangeId
{
    internal ExchangeId(string value)
    {
        Value = value;
    }

    public string Value { get; }

    public static IReadOnlyList<ExchangeId> Supported => ExchangeCatalog.Supported;

    public static ExchangeId Parse(string value) =>
        TryParse(value, out var exchange)
            ? exchange
            : throw new ArgumentException($"Unknown exchange '{value}'.", nameof(value));

    public static bool TryParse(string? value, out ExchangeId exchange)
    {
        foreach (var candidate in Supported)
        {
            if (string.Equals(candidate.Value, value, StringComparison.OrdinalIgnoreCase))
            {
                exchange = candidate;
                return true;
            }
        }

        exchange = default;
        return false;
    }

    /// <summary>
    /// Reads a comma-separated filter such as "Binance,OKX". A missing filter gives null (no filter);
    /// an unknown name gives false with an error naming the supported exchanges.
    /// </summary>
    public static bool TryParseList(
        string? exchanges, out IReadOnlyCollection<ExchangeId>? result, out string? error)
    {
        result = null;
        error = null;
        if (string.IsNullOrWhiteSpace(exchanges))
            return true;

        var parsed = new List<ExchangeId>();
        foreach (var item in exchanges.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var name = item.Trim();
            if (!TryParse(name, out var exchange))
            {
                error = $"Invalid exchange name: '{name}'. Valid values: {string.Join(", ", Supported.Select(supported => supported.Value))}";
                return false;
            }
            parsed.Add(exchange);
        }

        result = parsed.AsReadOnly();
        return true;
    }

    public override string ToString()
    {
        return Value;
    }
}
