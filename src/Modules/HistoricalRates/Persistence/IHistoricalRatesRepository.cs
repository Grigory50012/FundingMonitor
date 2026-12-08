
namespace FundingMonitor.HistoricalRates.Persistence;

public interface IHistoricalRatesRepository
{
    Task<IReadOnlyList<HistoricalFundingRate>> GetPaymentsAsync(
        PaymentsQuery query,
        CancellationToken cancellationToken);

    Task StoreHistoryAsync(
        IReadOnlyCollection<HistoricalFundingRate> rates,
        CancellationToken cancellationToken);
}
