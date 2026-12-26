namespace FundingMonitor.SharedKernel;

/// <summary>A normalized contract symbol: the base asset and the quote around a dash, upper case (BTC-USDT).</summary>
public readonly record struct Symbol
{
    private Symbol(string value)
    {
        Value = value;
    }

    public string Value { get; }

    public static Symbol Create(string value) =>
        TryCreate(value, out var symbol)
            ? symbol
            : throw new ArgumentException($"Invalid normalized symbol '{value}'.", nameof(value));

    public static bool TryCreate(string? value, out Symbol symbol)
    {
        var normalized = value?.Trim().ToUpperInvariant() ?? string.Empty;
        var separator = normalized.IndexOf('-', StringComparison.Ordinal);
        symbol = separator > 0 && separator < normalized.Length - 1
            ? new Symbol(normalized)
            : default;
        return symbol.Value is not null;
    }

    public override string ToString()
    {
        return Value;
    }
}