using FundingMonitor.CurrentRates.Contracts;
using FundingMonitor.SharedKernel;

namespace FundingMonitor.Arbitrage;

internal sealed record ArbitragePair(CurrentRateView A, CurrentRateView B)
{
    internal static decimal CalculatePriceSpreadPercent(decimal bidShort, decimal askLong) =>
        100m * (bidShort - askLong) / ((bidShort + askLong) / 2m);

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
