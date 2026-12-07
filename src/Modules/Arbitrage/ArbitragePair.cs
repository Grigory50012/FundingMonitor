using FundingMonitor.CurrentMarketData.Contracts;
using FundingMonitor.SharedKernel;

namespace FundingMonitor.Arbitrage;

internal sealed record ArbitragePair(CurrentMarketDataView A, CurrentMarketDataView B)
{
    internal static decimal CalculatePriceSpreadPercent(decimal bidShort, decimal askLong) =>
        100m * (bidShort - askLong) / ((bidShort + askLong) / 2m);

    /// <summary>
    /// Both legs traded at least the given USD amount in 24 hours. A leg with unknown volume
    /// does not pass: the filter promises enough volume, which cannot be checked.
    /// </summary>
    internal static bool HasVolume(decimal? volumeA, decimal? volumeB, decimal? minVolume24hUsd) =>
        minVolume24hUsd is not { } min || (volumeA >= min && volumeB >= min);

    internal static bool Matches(Symbol symbol, ExchangeId exchangeA, ExchangeId exchangeB,
        string? requestedSymbol, IReadOnlyCollection<ExchangeId>? exchanges)
    {
        if (exchanges is { Count: > 0 } && (!exchanges.Contains(exchangeA) || !exchanges.Contains(exchangeB)))
            return false;

        if (string.IsNullOrWhiteSpace(requestedSymbol))
            return true;

        var value = symbol.Value;
        var separator = value.IndexOf('-');
        var baseAsset = separator < 0 ? value : value[..separator];
        return value.Equals(requestedSymbol.Trim(), StringComparison.OrdinalIgnoreCase) ||
               baseAsset.Equals(requestedSymbol.Trim(), StringComparison.OrdinalIgnoreCase);
    }
}
