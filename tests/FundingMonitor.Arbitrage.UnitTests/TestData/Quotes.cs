using FundingMonitor.CurrentMarketData.Contracts;
using FundingMonitor.SharedKernel;

namespace FundingMonitor.Arbitrage.UnitTests.TestData;

internal static class Quotes
{
    /// <summary>A complete quote with the bid and the ask at the mark price; the next payment is in an hour.</summary>
    public static CurrentMarketDataView Create(
        string exchange,
        string symbol,
        decimal markPrice,
        decimal fundingRate,
        decimal apr,
        DateTimeOffset? lastSeenOnUtc = null,
        int? intervalHours = 8) => new(
        ExchangeId.Parse(exchange),
        Symbol.Create(symbol),
        markPrice,
        fundingRate,
        intervalHours,
        DateTimeOffset.UtcNow.AddHours(1),
        lastSeenOnUtc ?? DateTimeOffset.UtcNow,
        apr) { BidPrice = markPrice, AskPrice = markPrice };
}

internal sealed class StubCurrentMarketDataModule(IReadOnlyList<CurrentMarketDataView> rates) : ICurrentMarketDataModule
{
    public IReadOnlyList<CurrentMarketDataView> Rates { get; set; } = rates;

    public Task<IReadOnlyList<CurrentMarketDataView>> GetCurrentMarketDataAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Rates);
}
