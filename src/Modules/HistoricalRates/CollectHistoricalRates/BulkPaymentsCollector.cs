using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.HistoricalRates.Persistence;
using FundingMonitor.SharedKernel;

namespace FundingMonitor.HistoricalRates.CollectHistoricalRates;

/// <summary>Stores the last payments of many contracts with one request, on exchanges that have it.</summary>
internal sealed class BulkPaymentsCollector(
    IExchangeBulkHistoryModule exchange,
    IHistoricalRatesRepository repository,
    TimeProvider timeProvider)
{
    /// <summary>
    /// Stores the payments of the given symbols since <paramref name="from"/> and returns the latest regular
    /// payment of each. Null when the exchange has no such request or it failed (the gateway logs the reason):
    /// the contracts are then read one by one.
    /// </summary>
    public async Task<IReadOnlyDictionary<Symbol, DateTimeOffset>?> CollectAsync(
        ExchangeId exchangeId,
        IReadOnlySet<Symbol> symbols,
        DateTimeOffset from,
        CancellationToken cancellationToken)
    {
        var result = await exchange.GetAllHistoricalRatesAsync(
            exchangeId, from, timeProvider.GetUtcNow(), cancellationToken);
        if (result?.Value is not { } points)
            return null;

        var rates = points
            .Where(point => symbols.Contains(point.Symbol))
            .Select(HistoricalFundingRate.From)
            .ToArray();
        await repository.StoreHistoryAsync(rates, cancellationToken);
        return rates
            .Where(rate => !rate.IsSpecial)
            .GroupBy(rate => rate.Symbol)
            .ToDictionary(group => group.Key, group => group.Max(rate => rate.FundingTime));
    }
}
