namespace FundingMonitor.CurrentMarketData.Contracts;

public interface ICurrentMarketDataModule
{
    Task<IReadOnlyList<CurrentMarketDataView>> GetCurrentMarketDataAsync(
        CurrentMarketDataQuery query,
        CancellationToken cancellationToken);
}
