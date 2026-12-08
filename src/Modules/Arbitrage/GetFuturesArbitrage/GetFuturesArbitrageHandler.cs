using FundingMonitor.CurrentMarketData.Contracts;
using FundingMonitor.SharedKernel;

namespace FundingMonitor.Arbitrage.GetFuturesArbitrage;

public sealed class GetFuturesArbitrageHandler
{
    private readonly ArbitrageQuotes _quotes;

    internal GetFuturesArbitrageHandler(ArbitrageQuotes quotes) => _quotes = quotes;

    internal async Task<IReadOnlyList<FuturesArbitrageDto>> HandleAsync(
        GetFuturesArbitrageQuery query, CancellationToken cancellationToken)
    {
        var (_, pairs) = await _quotes.GetPairsAsync(cancellationToken);
        var opportunities = new List<FuturesArbitrageDto>();
        foreach (var pair in pairs)
        {
            if (!pair.Matches(query.Symbol, query.Exchanges) || !pair.HasVolume(query.MinVolume24hUsd))
                continue;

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
            if (query.MinPriceSpreadPercent is { } minSpread && spreadPercent < minSpread)
                continue;
            if (query.MaxAdverseAprPercent is { } maxExpense && (aprSpread is null || aprSpread < -maxExpense))
                continue;

            opportunities.Add(new FuturesArbitrageDto(
                pair.Coin.Value, a.Exchange.Value, b.Exchange.Value,
                a.Symbol.Value, b.Symbol.Value, pair.MultiplierA, pair.MultiplierB,
                a.BidPrice.Value, a.AskPrice.Value, b.BidPrice.Value, b.AskPrice.Value,
                spread, spreadPercent, aprSpread, shortRate.Exchange.Value, longRate.Exchange.Value,
                ExchangeCatalog.GetTradeUrl(a.Exchange, a.Symbol),
                ExchangeCatalog.GetTradeUrl(b.Exchange, b.Symbol),
                a.Volume24hUsd, b.Volume24hUsd, a.OpenInterestUsd, b.OpenInterestUsd));
        }

        return opportunities.OrderByDescending(opportunity => opportunity.PriceSpreadPercent).ToList().AsReadOnly();
    }

    private static decimal? GetApr(CurrentMarketDataView rate) =>
        rate is { FundingRate: not null, FundingIntervalHours: > 0 } ? rate.Apr : null;
}
