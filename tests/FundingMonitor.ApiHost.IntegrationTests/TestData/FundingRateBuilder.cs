using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.SharedKernel;

namespace FundingMonitor.ApiHost.IntegrationTests.TestData;

internal sealed class FundingRateBuilder
{
    private string _exchange = "Binance";
    private int _fundingIntervalHours = 8;
    private decimal _fundingRate = 0.0001m;
    private DateTimeOffset _lastSeenAt = DateTimeOffset.UtcNow;
    private decimal _markPrice = 65_000.50m;
    private readonly DateTimeOffset _nextFundingTime = new(2026, 7, 16, 16, 0, 0, TimeSpan.Zero);
    private string _symbol = "BTC-USDT";

    public FundingRateBuilder WithExchange(string exchange)
    {
        _exchange = exchange;
        return this;
    }

    public FundingRateBuilder WithSymbol(string symbol)
    {
        _symbol = symbol;
        return this;
    }

    public FundingRateBuilder WithFunding(
        decimal markPrice,
        decimal fundingRate,
        int intervalHours = 8)
    {
        _markPrice = markPrice;
        _fundingRate = fundingRate;
        _fundingIntervalHours = intervalHours;
        return this;
    }

    public FundingRateBuilder LastSeenAt(DateTimeOffset value)
    {
        _lastSeenAt = value;
        return this;
    }

    public CurrentRateSnapshot Build() => new(
        ExchangeId.Parse(_exchange),
        Symbol.Create(_symbol),
        _markPrice,
        _fundingRate,
        _fundingIntervalHours,
        _nextFundingTime,
        _lastSeenAt);
}
