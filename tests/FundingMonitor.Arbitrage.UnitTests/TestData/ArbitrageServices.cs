using FundingMonitor.Arbitrage.FundingHistory;
using FundingMonitor.Arbitrage.GetFundingArbitrage;
using FundingMonitor.Arbitrage.GetFuturesArbitrage;
using FundingMonitor.CurrentMarketData.Contracts;
using FundingMonitor.HistoricalRates.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FundingMonitor.Arbitrage.UnitTests.TestData;

/// <summary>The module's services over stubbed neighbour modules.</summary>
internal static class ArbitrageServices
{
    public static GetFundingArbitrageHandler FundingHandler(
        ICurrentMarketDataModule market, FundingHistoryCache? history = null, TimeProvider? time = null) =>
        new(Quotes(market, history, time), time);

    public static GetFuturesArbitrageHandler FuturesHandler(ICurrentMarketDataModule market) => new(Quotes(market));

    public static ArbitrageQuotes Quotes(
        ICurrentMarketDataModule market, FundingHistoryCache? history = null, TimeProvider? time = null) =>
        new(market, new ArbitrageSnapshotCache(
            Options.Create(new FundingArbitrageOptions()),
            history ?? History(new StubHistoricalRatesModule([])),
            time ?? TimeProvider.System));

    /// <summary>The history cache before its first load.</summary>
    public static FundingHistoryCache History(IHistoricalRatesModule module) =>
        new(new ServiceCollection().AddSingleton(module).BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            TimeProvider.System,
            NullLogger<FundingHistoryCache>.Instance);
}
