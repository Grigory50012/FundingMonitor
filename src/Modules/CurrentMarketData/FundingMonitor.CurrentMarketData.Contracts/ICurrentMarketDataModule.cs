namespace FundingMonitor.CurrentMarketData.Contracts;

public interface ICurrentMarketDataModule
{
    /// <summary>Fresh quotes of all exchanges, ordered by symbol and then exchange.</summary>
    Task<IReadOnlyList<CurrentMarketDataView>> GetCurrentMarketDataAsync(CancellationToken cancellationToken);
}
