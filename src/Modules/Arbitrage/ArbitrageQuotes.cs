using FundingMonitor.CurrentMarketData.Contracts;
using Microsoft.Extensions.Options;

namespace FundingMonitor.Arbitrage;

internal sealed class ArbitrageQuotes(
    ICurrentMarketDataModule rates,
    IOptions<FundingArbitrageOptions> options,
    TimeProvider timeProvider)
{
    internal async Task<(DateTimeOffset Now, IReadOnlyList<ArbitragePair> Pairs)> GetPairsAsync(
        CancellationToken cancellationToken)
    {
        var current = await rates.GetCurrentMarketDataAsync(new CurrentMarketDataQuery(null, null), cancellationToken);
        var now = timeProvider.GetUtcNow();
        var cutoff = now.AddMinutes(-options.Value.MaxRateAgeMinutes);
        var eligible = current
            .Where(rate => rate.IsActive && rate.LastSeenOnUtc >= cutoff &&
                           rate is { BidPrice: > 0m, AskPrice: > 0m } && rate.BidPrice <= rate.AskPrice)
            .OrderBy(rate => rate.Symbol.Value, StringComparer.Ordinal)
            .ThenBy(rate => rate.Exchange.Value, StringComparer.Ordinal);

        var pairs = new List<ArbitragePair>();
        foreach (var group in eligible.GroupBy(rate => rate.Symbol))
        {
            var quotes = group.ToArray();
            for (var first = 0; first < quotes.Length; first++)
            for (var second = first + 1; second < quotes.Length; second++)
            {
                if (quotes[first].Exchange != quotes[second].Exchange)
                    pairs.Add(new ArbitragePair(quotes[first], quotes[second]));
            }
        }

        return (now, pairs);
    }
}
