using FundingMonitor.SharedKernel;

namespace FundingMonitor.ExchangeIntegration.Contracts;

public interface IExchangeMarketDataModule
{
    Task<Result<CurrentRates>> GetCurrentRatesAsync(
        ExchangeId exchange,
        CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<HistoricalRatePoint>>> GetHistoricalRatesAsync(
        HistoricalRatesRequest request,
        CancellationToken cancellationToken);
}
