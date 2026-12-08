namespace FundingMonitor.SharedKernel;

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
        symbol = normalized.Length >= 3 && normalized.Contains('-', StringComparison.Ordinal)
            ? new Symbol(normalized)
            : default;
        return symbol.Value is not null;
    }

    public override string ToString()
    {
        return Value;
    }
}