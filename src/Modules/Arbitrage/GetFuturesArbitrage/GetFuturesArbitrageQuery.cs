using FundingMonitor.SharedKernel;

namespace FundingMonitor.Arbitrage.GetFuturesArbitrage;

internal sealed record GetFuturesArbitrageQuery(
    string? Symbol,
    IReadOnlyCollection<ExchangeId>? Exchanges,
    decimal? MinPriceSpreadPercent,
    decimal? MaxAdverseAprPercent);
