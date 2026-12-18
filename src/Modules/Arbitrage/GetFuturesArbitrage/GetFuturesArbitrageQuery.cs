using FundingMonitor.SharedKernel;

namespace FundingMonitor.Arbitrage.GetFuturesArbitrage;

internal sealed record GetFuturesArbitrageQuery(
    string? Symbol,
    IReadOnlyCollection<ExchangeId>? Exchanges,
    decimal? MinPriceSpreadPercent,
    decimal? MaxAdverseAprPercent,
    decimal? MinVolume24hUsd = null,
    AssetType? AssetType = null);
