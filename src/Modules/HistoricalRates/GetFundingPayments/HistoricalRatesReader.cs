using FundingMonitor.HistoricalRates.Contracts;
using FundingMonitor.HistoricalRates.Persistence;

namespace FundingMonitor.HistoricalRates.GetFundingPayments;

internal sealed class HistoricalRatesReader(IHistoricalRatesRepository repository, HistoryVersion version)
    : IHistoricalRatesModule
{
    public long Version => version.Current;

    public async Task<IReadOnlyList<FundingPaymentView>> GetPaymentsAsync(
        DateTimeOffset since,
        DateTimeOffset until,
        CancellationToken cancellationToken)
    {
        var payments = await repository.GetPaymentsAsync(new PaymentsQuery(since, until), cancellationToken);
        return payments
            .Select(payment => new FundingPaymentView(payment.Exchange, payment.Symbol, payment.FundingTime, payment.FundingRate, payment.IsSpecial))
            .ToArray();
    }
}
