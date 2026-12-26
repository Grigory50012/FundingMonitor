namespace FundingMonitor.Positions.Persistence;

/// <summary>
/// An arbitrage position entered by the user: two legs of one coin on different exchanges. Quantities
/// and entry prices are in the units of the exchange symbol, as the exchange shows them.
/// </summary>
internal sealed class PositionDb
{
    public const int MaxSymbolLength = 64;
    public const int MaxNoteLength = 500;
    /// <summary>Bounds of numeric(28,12): a larger number does not fit, a smaller one is stored as zero.</summary>
    public const decimal MinAmount = 0.000000000001m;
    public const decimal MaxAmount = 9_999_999_999_999_999m;

    public Guid Id { get; set; }
    public string Symbol { get; set; } = null!;
    public string ShortExchange { get; set; } = null!;
    public string ShortSymbol { get; set; } = null!;
    public string LongExchange { get; set; } = null!;
    public string LongSymbol { get; set; } = null!;
    public decimal ShortQuantity { get; set; }
    public decimal LongQuantity { get; set; }
    public decimal ShortEntryPrice { get; set; }
    public decimal LongEntryPrice { get; set; }
    public DateTimeOffset OpenedAtUtc { get; set; }
    public DateTimeOffset? ClosedAtUtc { get; set; }
    public string? Note { get; set; }
}
