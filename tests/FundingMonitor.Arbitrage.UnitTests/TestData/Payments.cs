using FundingMonitor.HistoricalRates.Contracts;
using FundingMonitor.SharedKernel;

namespace FundingMonitor.Arbitrage.UnitTests.TestData;

internal static class Payments
{
    /// <summary>Ten days of 8-hour payments at one rate, the latest 8 hours ago.</summary>
    public static IEnumerable<FundingPaymentView> Create(string exchange, string symbol, DateTimeOffset now, decimal rate) =>
        Enumerable.Range(1, 30).Select(index => new FundingPaymentView(
            ExchangeId.Parse(exchange), Symbol.Create(symbol), now.AddHours(-8 * index), rate));
}

internal sealed class StubHistoricalRatesModule(IReadOnlyList<FundingPaymentView> payments) : IHistoricalRatesModule
{
    public bool Fail { get; set; }
    public long Version { get; set; }
    public int Reads { get; private set; }

    public Task<IReadOnlyList<FundingPaymentView>> GetPaymentsAsync(
        DateTimeOffset since,
        DateTimeOffset until,
        CancellationToken cancellationToken)
    {
        Reads++;
        return Fail
            ? Task.FromException<IReadOnlyList<FundingPaymentView>>(new InvalidOperationException("Database is down"))
            : Task.FromResult<IReadOnlyList<FundingPaymentView>>(
                payments.Where(payment => payment.FundingTime > since && payment.FundingTime <= until).ToList());
    }
}
