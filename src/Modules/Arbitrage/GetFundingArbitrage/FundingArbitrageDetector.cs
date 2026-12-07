using FundingMonitor.CurrentRates.Contracts;

namespace FundingMonitor.Arbitrage.GetFundingArbitrage;

internal sealed class FundingArbitrageDetector(ArbitrageQuotes quotes)
{
    public async Task<IReadOnlyList<FundingArbitrageOpportunity>> DetectAsync(
        CancellationToken cancellationToken)
    {
        var (now, pairs) = await quotes.GetPairsAsync(cancellationToken);
        var opportunities = new List<FundingArbitrageOpportunity>();
        foreach (var (rateA, rateB) in pairs)
        {
            if (!HasFunding(rateA, now) || !HasFunding(rateB, now))
                continue;

            var intervalA = rateA.FundingIntervalHours!.Value;
            var intervalB = rateB.FundingIntervalHours!.Value;
            opportunities.Add(new FundingArbitrageOpportunity
            {
                Symbol = rateA.Symbol,
                ExchangeA = rateA.Exchange,
                ExchangeB = rateB.Exchange,
                BidPriceA = rateA.BidPrice!.Value,
                AskPriceA = rateA.AskPrice!.Value,
                BidPriceB = rateB.BidPrice!.Value,
                AskPriceB = rateB.AskPrice!.Value,
                FundingRateA = rateA.FundingRate!.Value,
                FundingRateB = rateB.FundingRate!.Value,
                AprA = rateA.Apr,
                AprB = rateB.Apr,
                FundingIntervalHoursA = intervalA,
                FundingIntervalHoursB = intervalB,
                PaymentsA = 24 / intervalA,
                PaymentsB = 24 / intervalB,
                NextFundingTimeA = rateA.NextFundingTime!.Value,
                NextFundingTimeB = rateB.NextFundingTime!.Value,
                LastSeenOnUtcA = rateA.LastSeenOnUtc,
                LastSeenOnUtcB = rateB.LastSeenOnUtc,
                Volume24hUsdA = rateA.Volume24hUsd,
                Volume24hUsdB = rateB.Volume24hUsd,
                OpenInterestUsdA = rateA.OpenInterestUsd,
                OpenInterestUsdB = rateB.OpenInterestUsd,
                FundingRateCapA = rateA.FundingRateCap,
                FundingRateCapB = rateB.FundingRateCap,
                FundingRateFloorA = rateA.FundingRateFloor,
                FundingRateFloorB = rateB.FundingRateFloor
            });
        }

        return opportunities.AsReadOnly();
    }

    private static bool HasFunding(CurrentRateView rate, DateTimeOffset now) =>
        rate is { FundingRate: not null, FundingIntervalHours: > 0 } && rate.NextFundingTime > now;
}
