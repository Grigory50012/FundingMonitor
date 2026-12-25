using FundingMonitor.SharedKernel;

namespace FundingMonitor.CurrentMarketData.Contracts;

public sealed record CurrentMarketDataView(
    ExchangeId Exchange,
    Symbol Symbol,
    decimal? MarkPrice,
    decimal? FundingRate,
    int? FundingIntervalHours,
    DateTimeOffset? NextFundingTime,
    DateTimeOffset LastSeenOnUtc,
    decimal Apr,
    decimal? BidPrice = null,
    decimal? AskPrice = null,
    decimal? Volume24hUsd = null,
    decimal? OpenInterestUsd = null,
    decimal? FundingRateCap = null,
    decimal? FundingRateFloor = null,
    DateTimeOffset? DelistingOnUtc = null,
    AssetType AssetType = AssetType.Crypto,
    bool FundingRateHeld = false);
