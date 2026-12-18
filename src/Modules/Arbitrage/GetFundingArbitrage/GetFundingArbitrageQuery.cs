using FundingMonitor.SharedKernel;

namespace FundingMonitor.Arbitrage.GetFundingArbitrage;

internal sealed record GetFundingArbitrageQuery(
    string? Symbol,
    IReadOnlyCollection<ExchangeId>? Exchanges,
    decimal? MinAprPercent = null,
    decimal? MaxAdversePriceSpreadPercent = null,
    bool SameFundingIntervalOnly = false,
    decimal? MinVolume24hUsd = null,
    AssetType? AssetType = null);
