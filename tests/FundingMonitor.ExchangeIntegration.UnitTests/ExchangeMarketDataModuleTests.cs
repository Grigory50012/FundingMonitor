using FundingMonitor.ExchangeIntegration;
using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.ExchangeIntegration.Gateways;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FundingMonitor.ExchangeIntegration.UnitTests;

public sealed class ExchangeMarketDataModuleTests
{
    [Fact]
    public void RegisteredGatewaysMatchSupportedExchanges()
    {
        var services = new ServiceCollection().AddLogging();
        services.AddExchangeIntegrationModule();
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        var registeredExchanges = scope.ServiceProvider.GetServices<IExchangeGateway>()
            .Select(gateway => gateway.Exchange.Value)
            .Order(StringComparer.Ordinal);
        var supportedExchanges = ExchangeId.Supported
            .Select(exchange => exchange.Value)
            .Order(StringComparer.Ordinal);

        Assert.Equal(supportedExchanges, registeredExchanges);
    }

    [Fact]
    public async Task GetCurrentRatesAsync_RegisteredGateway_ReturnsSnapshots()
    {
        var snapshot = new CurrentRateSnapshot(
            ExchangeId.Parse("Binance"), Symbol.Create("BTC-USDT"),
            100m, 0.001m, 8, DateTimeOffset.UtcNow.AddHours(1),
            DateTimeOffset.UtcNow);
        var sut = new ExchangeMarketDataModule([new StubGateway([snapshot])]);

        var result = await sut.GetCurrentRatesAsync(
            ExchangeId.Parse("Binance"), TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.Equal(snapshot, Assert.Single(result.Value!));
    }

    [Fact]
    public async Task GetCurrentRatesAsync_MissingGateway_ReturnsStableFailure()
    {
        var sut = new ExchangeMarketDataModule([]);

        var result = await sut.GetCurrentRatesAsync(
            ExchangeId.Parse("OKX"), TestContext.Current.CancellationToken);

        Assert.False(result.IsSuccess);
        Assert.Equal("Exchange.NotSupported", result.Error!.Code);
    }

    [Fact]
    public async Task GetHistoricalRatesAsync_ForwardsRequestOnlyToSelectedGateway()
    {
        var firstGateway = new StubGateway([]);
        var selectedGateway = new StubGateway([]) { Exchange = ExchangeId.Parse("Bybit") };
        var now = new DateTimeOffset(2026, 11, 26, 0, 0, 0, TimeSpan.Zero);
        var request = new HistoricalRatesRequest(
            selectedGateway.Exchange, Symbol.Create("BTC-USDT"), now.AddDays(-1), now);
        var rate = new HistoricalRatePoint(request.Exchange, request.Symbol, 0.001m, now.AddHours(-8), now);
        selectedGateway.HistoricalRates = [rate];
        IExchangeMarketDataModule module = new ExchangeMarketDataModule([firstGateway, selectedGateway]);
        var cancellationToken = TestContext.Current.CancellationToken;

        var result = await module.GetHistoricalRatesAsync(request, cancellationToken);

        Assert.True(result.IsSuccess);
        Assert.Equal(rate, Assert.Single(result.Value!));
        Assert.Same(request, selectedGateway.ReceivedHistoricalRequest);
        Assert.Equal<CancellationToken?>(cancellationToken, selectedGateway.ReceivedHistoricalToken);
        Assert.Null(firstGateway.ReceivedHistoricalRequest);
    }

    [Fact]
    public async Task GetHistoricalRatesAsync_MissingGateway_ReturnsStableFailure()
    {
        var gateway = new StubGateway([]);
        IExchangeMarketDataModule module = new ExchangeMarketDataModule([gateway]);
        var now = new DateTimeOffset(2026, 11, 26, 0, 0, 0, TimeSpan.Zero);
        var request = new HistoricalRatesRequest(
            ExchangeId.Parse("OKX"), Symbol.Create("BTC-USDT"), now.AddDays(-1), now);

        var result = await module.GetHistoricalRatesAsync(request, TestContext.Current.CancellationToken);

        Assert.False(result.IsSuccess);
        Assert.Equal("Exchange.NotSupported", result.Error!.Code);
        Assert.Null(gateway.ReceivedHistoricalRequest);
    }

    [Fact]
    public async Task GetOrderBookAsync_ForwardsSymbolToSelectedGateway_AndRejectsMissingOne()
    {
        var bybit = new StubGateway([]) { Exchange = ExchangeId.Parse("Bybit") };
        IExchangeOrderBookModule module = new ExchangeMarketDataModule([new StubGateway([]), bybit]);
        var symbol = Symbol.Create("FIGHT-USDT");

        var result = await module.GetOrderBookAsync(bybit.Exchange, symbol, TestContext.Current.CancellationToken);
        var missing = await module.GetOrderBookAsync(ExchangeId.Parse("OKX"), symbol, TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.Equal(symbol, bybit.ReceivedOrderBookSymbol);
        Assert.Equal("Exchange.NotSupported", missing.Error!.Code);
    }

    private sealed class StubGateway(IReadOnlyList<CurrentRateSnapshot> snapshots) : IExchangeGateway
    {
        public ExchangeId Exchange { get; init; } = ExchangeId.Parse("Binance");
        public IReadOnlyList<HistoricalRatePoint> HistoricalRates { get; set; } = [];
        public HistoricalRatesRequest? ReceivedHistoricalRequest { get; private set; }
        public CancellationToken? ReceivedHistoricalToken { get; private set; }

        public Task<Result<IReadOnlyList<CurrentRateSnapshot>>> GetCurrentRatesAsync(
            CancellationToken token) =>
            Task.FromResult(Result<IReadOnlyList<CurrentRateSnapshot>>.Success(snapshots));

        public Task<Result<IReadOnlyList<HistoricalRatePoint>>> GetHistoricalRatesAsync(
            HistoricalRatesRequest request,
            CancellationToken cancellationToken)
        {
            ReceivedHistoricalRequest = request;
            ReceivedHistoricalToken = cancellationToken;
            return Task.FromResult(Result<IReadOnlyList<HistoricalRatePoint>>.Success(HistoricalRates));
        }

        public Task<Result<IReadOnlyList<HistoricalRatePoint>>?> GetAllHistoricalRatesAsync(
            DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
            Task.FromResult<Result<IReadOnlyList<HistoricalRatePoint>>?>(null);

        public Symbol? ReceivedOrderBookSymbol { get; private set; }

        public Task<Result<OrderBookSnapshot>> GetOrderBookAsync(Symbol symbol, CancellationToken cancellationToken)
        {
            ReceivedOrderBookSymbol = symbol;
            return Task.FromResult(Result<OrderBookSnapshot>.Success(
                new OrderBookSnapshot(Exchange, symbol, [], [], DateTimeOffset.UnixEpoch)));
        }

    }
}
