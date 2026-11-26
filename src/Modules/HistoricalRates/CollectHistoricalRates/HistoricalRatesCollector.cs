using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.HistoricalRates.GetAprStats;
using FundingMonitor.HistoricalRates.Persistence;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Options;

namespace FundingMonitor.HistoricalRates.CollectHistoricalRates;

internal sealed class HistoricalRatesCollector(
    IExchangeMarketDataModule exchangeMarketData,
    IHistoricalRatesRepository repository,
    IOptions<HistoricalDataCollectionOptions> options,
    TimeProvider timeProvider,
    AprStatsCacheInvalidation cacheInvalidation)
{
    public async Task CollectAsync(
        ExchangeId exchange,
        Symbol symbol,
        CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var result = await exchangeMarketData.GetHistoricalRatesAsync(
            new HistoricalRatesRequest(
                exchange,
                symbol,
                now.AddMonths(-options.Value.MaxHistoryMonths),
                now,
                options.Value.ApiPageSize),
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
        if (rates.Length > 0)
            cacheInvalidation.Invalidate(symbol);
    }

    internal sealed class ExchangeRequestException(Error error)
        : Exception($"{error.Code}: {error.Description}")
    {
        public Error Error { get; } = error;
    }
}
