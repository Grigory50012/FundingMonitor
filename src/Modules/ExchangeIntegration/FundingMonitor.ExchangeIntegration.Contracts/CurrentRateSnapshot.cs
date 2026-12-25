using FundingMonitor.SharedKernel;

namespace FundingMonitor.ExchangeIntegration.Contracts;

/// <summary>
/// The latest quote of one exchange symbol. DelistingOnUtc is the settlement time of an announced
/// delisting: until then the exchange usually accepts only orders that close positions. AssetType is
/// what the contract tracks, as the exchange labels it (crypto when unknown). FundingRateHeld: the exchange
/// has no forecast for the new interval yet, so FundingRate is the last forecast before the payment.
/// MarkPrice is null when the exchange sent none: a zero would be taken for a price.
/// </summary>
public sealed record CurrentRateSnapshot(
    ExchangeId Exchange,
    Symbol Symbol,
    decimal? MarkPrice,
    decimal? FundingRate,
    int? FundingIntervalHours,
    DateTimeOffset? NextFundingTime,
    DateTimeOffset ObservedOnUtc,
    decimal? BidPrice = null,
    decimal? AskPrice = null,
    decimal? Volume24hUsd = null,
    decimal? OpenInterestUsd = null,
    decimal? FundingRateCap = null,
    decimal? FundingRateFloor = null,
    DateTimeOffset? DelistingOnUtc = null,
    AssetType AssetType = AssetType.Crypto,
    bool FundingRateHeld = false);
