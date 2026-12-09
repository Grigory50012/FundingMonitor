using FundingMonitor.CurrentMarketData.Contracts;
using FundingMonitor.HistoricalRates.CollectHistoricalRates;
using FundingMonitor.HistoricalRates.Persistence;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace FundingMonitor.HistoricalRates.UnitTests;

public sealed class HistoryCollectionScheduleTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 16, 0, 30, TimeSpan.Zero);
    private static readonly ExchangeId Binance = ExchangeId.Parse("Binance");
    private static readonly ExchangeId Okx = ExchangeId.Parse("OKX");

    private readonly FakeTimeProvider _clock = new(Now);
    private readonly HistoryCollectionSchedule _schedule;

    public HistoryCollectionScheduleTests() => _schedule = new HistoryCollectionSchedule(_clock);

    [Fact]
    public void ContractWithoutHistory_IsDue()
    {
        var contract = Contract("BTC-USDT", next: Now.AddHours(8).AddSeconds(-30));

        Assert.Single(_schedule.SelectDue(Binance, [contract]));
    }

    [Fact]
    public void LatestPaymentStored_IsNotDue()
    {
        // The 16:00 payment happened: the next one is at 00:00 on an 8-hour interval.
        var contract = Contract("BTC-USDT", next: Now.AddHours(8).AddSeconds(-30));
        Seed(contract, Now.AddSeconds(-30));

        Assert.Empty(_schedule.SelectDue(Binance, [contract]));
    }

    [Fact]
    public void LatestPaymentMissing_IsDue()
    {
        var contract = Contract("BTC-USDT", next: Now.AddHours(8).AddSeconds(-30));
        Seed(contract, Now.AddHours(-8).AddSeconds(-30));

        Assert.Single(_schedule.SelectDue(Binance, [contract]));
    }

    [Fact]
    public void PaymentTimeJitter_IsTolerated()
    {
        // Binance stamps payments a few milliseconds off the scheduled time.
        var contract = Contract("BTC-USDT", next: Now.AddHours(8).AddSeconds(-30));
        Seed(contract, Now.AddSeconds(-30).AddMilliseconds(-5));

        Assert.Empty(_schedule.SelectDue(Binance, [contract]));
    }

    [Fact]
    public void OtherExchange_IsNotSelected()
    {
        var contract = Contract("BTC-USDT", next: Now.AddHours(8), exchange: Okx);

        Assert.Empty(_schedule.SelectDue(Binance, [contract]));
    }

    [Fact]
    public void UnpublishedPayment_IsRetriedWithGrowingDelay()
    {
        var contract = Contract("BTC-USDT", next: Now.AddHours(8).AddSeconds(-30));
        Seed(contract, Now.AddHours(-8).AddSeconds(-30));

        Assert.False(_schedule.RecordSuccess(contract, Now.AddHours(-8).AddSeconds(-30)));
        Assert.Empty(_schedule.SelectDue(Binance, [contract]));
        // The next pass may start a moment before the delay ends.
        _clock.Advance(TimeSpan.FromMinutes(1) - TimeSpan.FromMilliseconds(100));
        Assert.Single(_schedule.SelectDue(Binance, [contract]));

        Assert.False(_schedule.RecordSuccess(contract, null));
        _clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Empty(_schedule.SelectDue(Binance, [contract]));
        _clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Single(_schedule.SelectDue(Binance, [contract]));
    }

    [Fact]
    public void PublishedPayment_EndsTheRetries()
    {
        var contract = Contract("BTC-USDT", next: Now.AddHours(8).AddSeconds(-30));

        Assert.True(_schedule.RecordSuccess(contract, Now.AddSeconds(-30)));

        Assert.Empty(_schedule.SelectDue(Binance, [contract]));
    }

    [Fact]
    public void FailureDelay_DoublesUpToAnHour()
    {
        var contract = Contract("BTC-USDT", next: Now.AddHours(8).AddSeconds(-30));

        var delays = Enumerable.Range(0, 8).Select(_ => _schedule.RecordFailure(contract).TotalMinutes).ToArray();

        Assert.Equal([1, 2, 4, 8, 16, 32, 60, 60], delays);
    }

    [Fact]
    public void NextPayment_IsCollectedDespiteTheDelay()
    {
        // A delay waits for one payment; once the contract moves on, the new payment is collected at once.
        var contract = Contract("BTC-USDT", next: Now.AddMinutes(30), interval: 1);
        for (var attempt = 0; attempt < 7; attempt++)
            _schedule.RecordFailure(contract);
        Assert.Empty(_schedule.SelectDue(Binance, [contract]));

        _clock.Advance(TimeSpan.FromMinutes(31));
        var moved = contract with { NextFundingTime = contract.NextFundingTime!.Value.AddHours(1) };

        Assert.Single(_schedule.SelectDue(Binance, [moved]));
    }

    [Fact]
    public void NextPayment_StartsTheDelayOver()
    {
        var contract = Contract("BTC-USDT", next: Now.AddMinutes(30), interval: 1);
        for (var attempt = 0; attempt < 7; attempt++)
            _schedule.RecordFailure(contract);

        _clock.Advance(TimeSpan.FromMinutes(31));
        var moved = contract with { NextFundingTime = contract.NextFundingTime!.Value.AddHours(1) };

        Assert.False(_schedule.RecordSuccess(moved, null));
        Assert.Equal(HistoryCollectionSchedule.FirstRetryDelay * 2, _schedule.RecordFailure(moved));
    }

    [Fact]
    public void UnknownInterval_IsRefreshedEveryEightHours()
    {
        var contract = Contract("BTC-USDT", next: null);
        Assert.Single(_schedule.SelectDue(Binance, [contract]));

        Assert.True(_schedule.RecordSuccess(contract, Now.AddHours(-1)));
        _clock.Advance(TimeSpan.FromHours(8).Subtract(TimeSpan.FromSeconds(1)));
        Assert.Empty(_schedule.SelectDue(Binance, [contract]));
        _clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Single(_schedule.SelectDue(Binance, [contract]));
    }

    [Fact]
    public void UnknownInterval_FailureIsRetriedAfterTheDelay()
    {
        var contract = Contract("BTC-USDT", next: null);

        var delay = _schedule.RecordFailure(contract);
        Assert.Empty(_schedule.SelectDue(Binance, [contract]));
        _clock.Advance(delay);
        Assert.Single(_schedule.SelectDue(Binance, [contract]));

        Assert.True(_schedule.RecordSuccess(contract, Now.AddHours(-1)));
        Assert.Empty(_schedule.SelectDue(Binance, [contract]));
    }

    [Fact]
    public void PausedExchange_SelectsNothingUntilThePauseEnds()
    {
        var contract = Contract("BTC-USDT", next: Now.AddHours(8));

        var until = _schedule.PauseExchange(Binance);

        Assert.Equal(Now.AddMinutes(15), until);
        Assert.Empty(_schedule.SelectDue(Binance, [contract]));
        Assert.Single(_schedule.SelectDue(Okx, [contract with { Exchange = Okx }]));
        _clock.Advance(TimeSpan.FromMinutes(15));
        Assert.Single(_schedule.SelectDue(Binance, [contract]));
    }

    [Fact]
    public void OlderPayment_DoesNotMoveTheLatestBack()
    {
        var contract = Contract("BTC-USDT", next: Now.AddHours(8).AddSeconds(-30));
        Seed(contract, Now.AddSeconds(-30));

        Assert.True(_schedule.RecordSuccess(contract, Now.AddDays(-1)));
        Assert.Empty(_schedule.SelectDue(Binance, [contract]));
    }

    private void Seed(CurrentMarketDataView contract, DateTimeOffset latest) =>
        _schedule.Seed([new LatestPayment(contract.Exchange, contract.Symbol, latest)]);

    internal static CurrentMarketDataView Contract(
        string symbol,
        DateTimeOffset? next,
        int interval = 8,
        ExchangeId? exchange = null) => new(
        exchange ?? Binance,
        Symbol.Create(symbol),
        MarkPrice: 100m,
        FundingRate: 0.0001m,
        FundingIntervalHours: next is null ? null : interval,
        NextFundingTime: next,
        LastSeenOnUtc: Now,
        Apr: 10m);
}
