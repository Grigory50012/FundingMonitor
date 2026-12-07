using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.HistoricalRates.Persistence;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Options;

namespace FundingMonitor.HistoricalRates.CollectHistoricalRates;

internal sealed class HistoricalRatesCollector(
    IExchangeMarketDataModule exchangeMarketData,
    IHistoricalRatesRepository repository,
    IOptions<HistoricalDataCollectionOptions> options,
    TimeProvider timeProvider)
{
    internal static readonly TimeSpan Overlap = TimeSpan.FromDays(1);

    public async Task CollectAsync(
        ExchangeId exchange,
        Symbol symbol,
        CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var from = await GetStartAsync(exchange, symbol, now, cancellationToken);
        var result = await exchangeMarketData.GetHistoricalRatesAsync(
            new HistoricalRatesRequest(exchange, symbol, from, now, options.Value.ApiPageSize),
            cancellationToken);
        if (!result.IsSuccess || result.Value is null)
            throw new ExchangeRequestException(result.Error!);

        var rates = result.Value.Select(point => new HistoricalFundingRate(
            point.Exchange,
            point.Symbol,
            point.FundingRate,
            point.FundingTime,
            point.CollectedOnUtc)).ToArray();

        await repository.StoreHistoryAsync(
            rates,
            cancellationToken);
    }

    /// <summary>
    /// A new pair gets the full <see cref="HistoricalDataCollectionOptions.MaxHistoryMonths"/> window.
    /// A known pair is fetched from its last stored payment minus <see cref="Overlap"/>,
    /// so late corrections by the exchange are still upserted.
    /// </summary>
    private async Task<DateTimeOffset> GetStartAsync(
        ExchangeId exchange, Symbol symbol, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var windowStart = now.AddMonths(-options.Value.MaxHistoryMonths);
        var lastFundingTime = await repository.GetLastFundingTimeAsync(exchange, symbol, cancellationToken);
        if (lastFundingTime is null)
            return windowStart;
        var incrementalStart = lastFundingTime.Value - Overlap;
        return incrementalStart > windowStart ? incrementalStart : windowStart;
    }

    internal sealed class ExchangeRequestException(Error error)
        : Exception($"{error.Code}: {error.Description}")
    {
        public Error Error { get; } = error;
    }
}
