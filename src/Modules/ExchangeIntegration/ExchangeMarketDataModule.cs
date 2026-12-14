using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.ExchangeIntegration.Gateways;
using FundingMonitor.SharedKernel;

namespace FundingMonitor.ExchangeIntegration;

internal sealed class ExchangeMarketDataModule : IExchangeMarketDataModule, IExchangeOrderBookModule
{
    private readonly IReadOnlyDictionary<ExchangeId, IExchangeGateway> _gateways;

    public ExchangeMarketDataModule(IEnumerable<IExchangeGateway> gateways)
    {
        _gateways = gateways.ToDictionary(gateway => gateway.Exchange);
    }

    public Task<Result<IReadOnlyList<CurrentRateSnapshot>>> GetCurrentRatesAsync(
        ExchangeId exchange,
        CancellationToken cancellationToken) =>
        _gateways.TryGetValue(exchange, out var gateway)
            ? gateway.GetCurrentRatesAsync(cancellationToken)
            : Task.FromResult(NotSupported<IReadOnlyList<CurrentRateSnapshot>>(exchange));

    public Task<Result<IReadOnlyList<HistoricalRatePoint>>> GetHistoricalRatesAsync(
        HistoricalRatesRequest request,
        CancellationToken cancellationToken) =>
        _gateways.TryGetValue(request.Exchange, out var gateway)
            ? gateway.GetHistoricalRatesAsync(request, cancellationToken)
            : Task.FromResult(NotSupported<IReadOnlyList<HistoricalRatePoint>>(request.Exchange));

    public Task<Result<OrderBookSnapshot>> GetOrderBookAsync(
        ExchangeId exchange,
        Symbol symbol,
        CancellationToken cancellationToken) =>
        _gateways.TryGetValue(exchange, out var gateway)
            ? gateway.GetOrderBookAsync(symbol, cancellationToken)
            : Task.FromResult(NotSupported<OrderBookSnapshot>(exchange));

    private static Result<T> NotSupported<T>(ExchangeId exchange) =>
        Result<T>.Failure(
            new Error(
                "Exchange.NotSupported",
                $"Exchange '{exchange}' is not supported."));
}
