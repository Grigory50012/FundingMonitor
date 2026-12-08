
namespace FundingMonitor.HistoricalRates.Persistence;

public interface IHistoricalRatesRepository
{
    Task<IReadOnlyList<HistoricalFundingRate>> GetPaymentsAsync(
        PaymentsQuery query,
        CancellationToken cancellationToken);

    /// <summary>The time of the latest stored payment of every contract.</summary>
    Task<IReadOnlyList<LatestPayment>> GetLatestPaymentsAsync(CancellationToken cancellationToken);

    Task StoreHistoryAsync(
        IReadOnlyCollection<HistoricalFundingRate> rates,
        CancellationToken cancellationToken);
}
