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

    public static IReadOnlyCollection<ExchangeId>? ParseList(string? exchanges)
    {
        if (string.IsNullOrWhiteSpace(exchanges))
            return null;

        return exchanges.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(name => ParseListItem(name.Trim()))
            .ToArray();
    }

    private static ExchangeId ParseListItem(string name) =>
        TryParse(name, out var exchange)
            ? exchange
            : throw new ArgumentException(
                $"Invalid exchange name: '{name}'. Valid values: {string.Join(", ", Supported.Select(item => item.Value))}");

    public override string ToString()
    {
        return Value;
    }
}
