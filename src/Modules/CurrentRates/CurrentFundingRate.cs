using FundingMonitor.SharedKernel;

namespace FundingMonitor.CurrentRates;

internal sealed record CurrentFundingRate
{
    public required ExchangeId Exchange { get; init; }
    public required Symbol Symbol { get; init; }
    public required string BaseAsset { get; init; }
    public required string QuoteAsset { get; init; }
    public required decimal MarkPrice { get; init; }
    public decimal? BidPrice { get; init; }
    public decimal? AskPrice { get; init; }
    /// <summary>Traded in the last 24 hours, USD.</summary>
    public decimal? Volume24hUsd { get; init; }
    /// <summary>Open positions, USD.</summary>
    public decimal? OpenInterestUsd { get; init; }
    public required decimal IndexPrice { get; init; }
    public required decimal? FundingRate { get; init; }
    public required int? FundingIntervalHours { get; init; }
    public required DateTimeOffset? NextFundingTime { get; init; }
    public required DateTimeOffset LastSeenOnUtc { get; init; }
    public bool IsActive { get; init; } = true;

    public decimal Apr => FundingRate is { } rate && FundingIntervalHours is > 0
        ? rate * 100m * (365m * 24m / FundingIntervalHours.Value)
        : 0m;

    public decimal Deviation =>
        IndexPrice > 0 ? (MarkPrice / IndexPrice - 1m) * 100m : 0m;
}
