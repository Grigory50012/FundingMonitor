using FundingMonitor.Arbitrage.GetFundingArbitrage;
using FundingMonitor.CurrentMarketData.Contracts;
using FundingMonitor.SharedKernel;
using Xunit;

namespace FundingMonitor.Arbitrage.UnitTests.GetFundingArbitrage;

public sealed class FundingArbitrageOpportunityTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void CalculatedProperties_UseAprDirectionAndSignedEntrySpread()
    {
        var opportunity = FundingArbitrageOpportunity.TryCreate(new ArbitragePair(
            Rate("Binance", bid: 98m, ask: 100m, fundingRate: 0.001m, intervalHours: 8, apr: -109.5m),
            Rate("Bybit", bid: 99m, ask: 101m, fundingRate: -0.001m, intervalHours: 1, apr: 109.5m)), Now);

        Assert.NotNull(opportunity);
        Assert.Equal(-1m, opportunity.PriceSpread);
        Assert.Equal(-100m / 99.5m, opportunity.PriceSpreadPercent);
        Assert.Equal(219m, opportunity.AprSpread);
        Assert.Equal((3, 24), (opportunity.PaymentsA, opportunity.PaymentsB));
        Assert.Equal(ExchangeId.Parse("Bybit"), opportunity.Short.Exchange);
        Assert.Equal(ExchangeId.Parse("Binance"), opportunity.Long.Exchange);
    }

    [Fact]
    public void TryCreate_RejectsLegWithoutKnownInterval()
    {
        var pair = new ArbitragePair(
            Rate("Binance", 100m, 100m, 0.001m, intervalHours: null, apr: 0m),
            Rate("Bybit", 100m, 100m, 0.001m, intervalHours: 8, apr: 109.5m));

        Assert.Null(FundingArbitrageOpportunity.TryCreate(pair, Now));
    }

    [Fact]
    public void TryCreateDirected_KeepsGivenSidesAndSignsAprSpread()
    {
        // A leg that has just paid still counts: the position is open until it is closed.
        var paid = Rate("Bybit", bid: 99m, ask: 101m, fundingRate: -0.001m, intervalHours: 1, apr: 109.5m)
            with { NextFundingTime = Now.AddMinutes(-1) };
        var pair = new ArbitragePair(
            Rate("Binance", bid: 98m, ask: 100m, fundingRate: 0.001m, intervalHours: 8, apr: -109.5m), paid);

        var opportunity = FundingArbitrageOpportunity.TryCreateDirected(pair, ExchangeId.Parse("Binance"));

        Assert.NotNull(opportunity);
        Assert.Equal(ExchangeId.Parse("Binance"), opportunity.Short.Exchange);
        Assert.Equal(ExchangeId.Parse("Bybit"), opportunity.Long.Exchange);
        Assert.Equal(-219m, opportunity.AprSpread);
        Assert.Equal(98m - 101m, opportunity.PriceSpread);
        Assert.Null(FundingArbitrageOpportunity.TryCreate(pair, Now));
    }

    [Fact]
    public void TryCreateDirected_RejectsExchangeThatIsNotALeg()
    {
        var pair = new ArbitragePair(
            Rate("Binance", 100m, 100m, 0.001m, intervalHours: 8, apr: 109.5m),
            Rate("Bybit", 100m, 100m, 0.001m, intervalHours: 8, apr: 109.5m));

        Assert.Null(FundingArbitrageOpportunity.TryCreateDirected(pair, ExchangeId.Parse("OKX")));
    }

    private static CurrentMarketDataView Rate(
        string exchange, decimal bid, decimal ask, decimal fundingRate, int? intervalHours, decimal apr) => new(
        ExchangeId.Parse(exchange), Symbol.Create("BTC-USDT"), bid, fundingRate, intervalHours,
        Now.AddHours(1), Now, apr) { BidPrice = bid, AskPrice = ask };
}
