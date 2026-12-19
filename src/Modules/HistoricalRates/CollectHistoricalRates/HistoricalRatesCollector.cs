using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.HistoricalRates.Persistence;
using FundingMonitor.SharedKernel;

namespace FundingMonitor.HistoricalRates.CollectHistoricalRates;

internal sealed class HistoricalRatesCollector(
    IExchangeMarketDataModule exchangeMarketData,
    IHistoricalRatesRepository repository,
    TimeProvider timeProvider)
{
    /// <summary>
    /// Every collection re-reads this window, so a gap anywhere in it is filled by the next payment.
    /// It covers the 30 days the frontend shows plus the payment before them.
    /// </summary>
    internal const int HistoryDays = 31;

    /// <summary>Stores the history window and returns the time of its latest payment, if any.</summary>
    public async Task<DateTimeOffset?> CollectAsync(
        ExchangeId exchange,
        Symbol symbol,
        CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var result = await exchangeMarketData.GetHistoricalRatesAsync(
            new HistoricalRatesRequest(
                exchange,
                symbol,
                now.AddDays(-HistoryDays),
                now),
            cancellationToken);
        if (!result.IsSuccess || result.Value is null)
            throw new ExchangeRequestException(result.Error!);

        var rates = result.Value.Select(point => new HistoricalFundingRate(
            point.Exchange,
            point.Symbol,
            point.FundingRate,
            point.FundingTime,
            point.CollectedOnUtc,
            point.IsSpecial)).ToArray();

        await repository.StoreHistoryAsync(
            rates,
            cancellationToken);
        return rates.Length == 0 ? null : rates.Max(rate => rate.FundingTime);
    }

    internal sealed class ExchangeRequestException(Error error)
        : Exception($"{error.Code}: {error.Description}")
    {
        public Error Error { get; } = error;
    }
}
