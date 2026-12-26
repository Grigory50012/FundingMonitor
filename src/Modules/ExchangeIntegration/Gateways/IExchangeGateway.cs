using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.SharedKernel;

namespace FundingMonitor.ExchangeIntegration.Gateways;

internal interface IExchangeGateway
{
    ExchangeId Exchange { get; }

    Task<Result<IReadOnlyList<CurrentRateSnapshot>>> GetCurrentRatesAsync(
        CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<HistoricalRatePoint>>> GetHistoricalRatesAsync(
        HistoricalRatesRequest request,
        CancellationToken cancellationToken);

    /// <summary>Payments of all contracts at once; null when the exchange has no such request.</summary>
    Task<Result<IReadOnlyList<HistoricalRatePoint>>?> GetAllHistoricalRatesAsync(
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken);

    Task<Result<OrderBookSnapshot>> GetOrderBookAsync(
        Symbol symbol,
        CancellationToken cancellationToken);
}
