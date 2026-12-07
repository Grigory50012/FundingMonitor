using FundingMonitor.SharedKernel;


namespace FundingMonitor.HistoricalRates.Persistence;

public interface IHistoricalRatesRepository
{
    Task<IReadOnlyList<HistoricalFundingRate>> GetHistoryAsync(
        HistoricalRatesQuery query,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<HistoricalFundingRate>> GetPaymentsAsync(
        DateTimeOffset since,
        DateTimeOffset until,
        CancellationToken cancellationToken);

    Task<DateTimeOffset?> GetLastFundingTimeAsync(
        ExchangeId exchange,
        Symbol symbol,
        CancellationToken cancellationToken);

    Task StoreHistoryAsync(
        IReadOnlyCollection<HistoricalFundingRate> rates,
        CancellationToken cancellationToken);
}
