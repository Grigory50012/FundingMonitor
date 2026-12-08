using FundingMonitor.CurrentMarketData.Contracts;
using FundingMonitor.SharedKernel;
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
        var settings = options.Value;
        var cutoff = now.AddMinutes(-settings.MaxRateAgeMinutes);
        var eligible = current
            .Where(rate => rate.IsActive && rate.LastSeenOnUtc >= cutoff &&
                           rate is { BidPrice: > 0m, AskPrice: > 0m } && rate.BidPrice <= rate.AskPrice)
            .OrderBy(rate => rate.Symbol.Value, StringComparer.Ordinal)
            .ThenBy(rate => rate.Exchange.Value, StringComparer.Ordinal);

        var pairs = new List<ArbitragePair>();
        // One coin may be named differently: 1000PEPE on Binance, PEPE on OKX, PUMPFUN on Bybit.
        foreach (var group in eligible.GroupBy(rate => ExchangeCatalog.ResolveCoin(rate.Exchange, rate.Symbol).Coin))
        {
            var quotes = group.OrderBy(rate => rate.Exchange.Value, StringComparer.Ordinal)
                .ThenBy(rate => rate.Symbol.Value, StringComparer.Ordinal).ToArray();
            for (var first = 0; first < quotes.Length; first++)
            for (var second = first + 1; second < quotes.Length; second++)
            {
                if (quotes[first].Exchange == quotes[second].Exchange)
                    continue;
                var pair = new ArbitragePair(quotes[first], quotes[second]);
                if (PriceRatio(pair) <= settings.MaxPriceRatio)
                    pairs.Add(pair);
            }
        }

        return (now, pairs);
    }

    private static decimal PriceRatio(ArbitragePair pair)
    {
        var a = pair.PerCoin(pair.A, (pair.A.BidPrice!.Value + pair.A.AskPrice!.Value) / 2m);
        var b = pair.PerCoin(pair.B, (pair.B.BidPrice!.Value + pair.B.AskPrice!.Value) / 2m);
        return Math.Max(a, b) / Math.Min(a, b);
    }
}
