using FundingMonitor.SharedKernel;

namespace FundingMonitor.ExchangeIntegration.Contracts;

/// <summary>
/// Funding payments of all contracts of an exchange in one request. Only Binance has it: Bybit and OKX
/// give the history of one symbol at a time.
/// </summary>
public interface IExchangeBulkHistoryModule
{
    /// <summary>
    /// Payments of every contract with a funding time in [from, to], or null when the exchange has no such
    /// request. Meant for the last hours: a payment time of many contracts fills most of a page.
    /// </summary>
    Task<Result<IReadOnlyList<HistoricalRatePoint>>?> GetAllHistoricalRatesAsync(
        ExchangeId exchange,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken);
}
