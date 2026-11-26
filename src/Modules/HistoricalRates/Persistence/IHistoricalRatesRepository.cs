
namespace FundingMonitor.HistoricalRates.Persistence;

public interface IHistoricalRatesRepository
{
    Task<IReadOnlyList<HistoricalFundingRate>> GetHistoryAsync(
        HistoricalRatesQuery query,
        CancellationToken cancellationToken);

    Task StoreHistoryAsync(
        IReadOnlyCollection<HistoricalFundingRate> rates,
        CancellationToken cancellationToken);
}
