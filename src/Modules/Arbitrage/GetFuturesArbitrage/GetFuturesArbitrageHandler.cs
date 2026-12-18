using FundingMonitor.CurrentMarketData.Contracts;
using FundingMonitor.SharedKernel;

namespace FundingMonitor.Arbitrage.GetFuturesArbitrage;

/// <summary>A futures opportunity of the snapshot with its response row, built once per snapshot.</summary>
internal sealed record FuturesArbitrageEntry(ArbitragePair Pair, FuturesArbitrageDto Dto);

public sealed class GetFuturesArbitrageHandler
{
    private readonly ArbitrageQuotes _quotes;

    internal GetFuturesArbitrageHandler(ArbitrageQuotes quotes) => _quotes = quotes;

    internal async Task<IReadOnlyList<FuturesArbitrageDto>> HandleAsync(
        GetFuturesArbitrageQuery query, CancellationToken cancellationToken)
    {
        var snapshot = await _quotes.GetSnapshotAsync(cancellationToken);
        // The snapshot is already sorted by price spread; filtering keeps the order.
        return snapshot.Futures
            .Where(entry => Matches(entry, query))
            .Select(entry => entry.Dto)
            .ToList()
            .AsReadOnly();
    }

    /// <summary>Pairs with a positive entry price spread, the widest spread first.</summary>
    internal static IReadOnlyList<FuturesArbitrageEntry> Build(IReadOnlyList<ArbitragePair> pairs)
    {
        var entries = new List<FuturesArbitrageEntry>();
        foreach (var pair in pairs)
        {
            var (a, b) = (pair.A, pair.B);
            // Prices of one coin: the legs may list it per a different number of units.
            var (bidA, askA) = (pair.PerCoin(a, a.BidPrice!.Value), pair.PerCoin(a, a.AskPrice!.Value));
            var (bidB, askB) = (pair.PerCoin(b, b.BidPrice!.Value), pair.PerCoin(b, b.AskPrice!.Value));
            var spreadShortA = bidA - askB;
            var spreadShortB = bidB - askA;
            var shortA = spreadShortA >= spreadShortB;
            var (shortRate, longRate) = shortA ? (a, b) : (b, a);
            var spread = Math.Max(spreadShortA, spreadShortB);
            if (spread <= 0m)
                continue;

            var spreadPercent = shortA
                ? ArbitragePair.CalculatePriceSpreadPercent(bidA, askB)
                : ArbitragePair.CalculatePriceSpreadPercent(bidB, askA);
            var aprSpread = GetApr(shortRate) - GetApr(longRate);
            entries.Add(new FuturesArbitrageEntry(pair, new FuturesArbitrageDto(
                pair.Coin.Value, a.Exchange.Value, b.Exchange.Value,
                a.Symbol.Value, b.Symbol.Value, pair.MultiplierA, pair.MultiplierB,
                a.BidPrice.Value, a.AskPrice.Value, b.BidPrice.Value, b.AskPrice.Value,
                spread, spreadPercent, aprSpread, shortRate.Exchange.Value, longRate.Exchange.Value,
                ExchangeCatalog.GetTradeUrl(a.Exchange, a.Symbol),
                ExchangeCatalog.GetTradeUrl(b.Exchange, b.Symbol),
                a.Volume24hUsd, b.Volume24hUsd, a.OpenInterestUsd, b.OpenInterestUsd,
                a.DelistingOnUtc, b.DelistingOnUtc, pair.AssetType.ToApiName())));
        }

        return entries.OrderByDescending(entry => entry.Dto.PriceSpreadPercent).ToArray();
    }

    private static bool Matches(FuturesArbitrageEntry entry, GetFuturesArbitrageQuery query) =>
        entry.Pair.Matches(query.Symbol, query.Exchanges, query.AssetType) &&
        entry.Pair.HasVolume(query.MinVolume24hUsd) &&
        (query.MinPriceSpreadPercent is not { } minSpread || entry.Dto.PriceSpreadPercent >= minSpread) &&
        (query.MaxAdverseAprPercent is not { } maxExpense ||
         (entry.Dto.AprSpread is { } aprSpread && aprSpread >= -maxExpense));

    private static decimal? GetApr(CurrentMarketDataView rate) =>
        rate is { FundingRate: not null, FundingIntervalHours: > 0 } ? rate.Apr : null;
}
