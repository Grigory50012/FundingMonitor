namespace FundingMonitor.HistoricalRates.Contracts;

public interface IHistoricalRatesModule
{
    /// <summary>
    /// Grows whenever stored payments change. Read it before the payments: a change made while they are
    /// being read then shows as a newer version.
    /// </summary>
    long Version { get; }

    /// <summary>Funding payments of every contract with a funding time in [since, until].</summary>
    Task<IReadOnlyList<FundingPaymentView>> GetPaymentsAsync(
        DateTimeOffset since,
        DateTimeOffset until,
        CancellationToken cancellationToken);
}
