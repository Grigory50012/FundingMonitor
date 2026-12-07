namespace FundingMonitor.HistoricalRates.Contracts;

public interface IHistoricalRatesModule
{
    /// <summary>Funding payments of every contract with a funding time in (since, until].</summary>
    Task<IReadOnlyList<FundingPaymentView>> GetPaymentsAsync(
        DateTimeOffset since,
        DateTimeOffset until,
        CancellationToken cancellationToken);
}
