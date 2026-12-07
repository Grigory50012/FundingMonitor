using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.ExchangeIntegration.GetExchangeHealth;
using FundingMonitor.ExchangeIntegration.Gateways;
using FundingMonitor.SharedKernel;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace FundingMonitor.ExchangeIntegration.UnitTests;

public sealed class GetExchangeHealthTests
{
    [Fact]
    public async Task GetHealth_ChecksGatewaysConcurrentlyAndReturnsSortedAvailability()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var bybit = new HealthGateway("Bybit");
        var binance = new HealthGateway("Binance");
        var controller = new ExchangesController([bybit, binance]);

        var response = controller.GetHealth(cancellationToken);
        Assert.Equal<CancellationToken?>(cancellationToken, bybit.ReceivedToken);
        Assert.Equal<CancellationToken?>(cancellationToken, binance.ReceivedToken);
        Assert.False(response.IsCompleted);

        bybit.Complete(isAvailable: false);
        binance.Complete(isAvailable: true);

        var result = await response.WaitAsync(cancellationToken);
        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var availability = Assert.IsType<Dictionary<string, bool>>(ok.Value);
        Assert.Equal(new[] { "Binance", "Bybit" }, availability.Keys);
        Assert.True(availability["Binance"]);
        Assert.False(availability["Bybit"]);
    }

    private sealed class HealthGateway(string exchange) : IExchangeGateway
    {
        private readonly TaskCompletionSource<bool> pendingCheck =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ExchangeId Exchange { get; } = ExchangeId.Parse(exchange);
        public CancellationToken? ReceivedToken { get; private set; }

        public Task<bool> CheckHealthAsync(CancellationToken cancellationToken)
        {
            ReceivedToken = cancellationToken;
            return pendingCheck.Task;
        }

        public void Complete(bool isAvailable) => pendingCheck.SetResult(isAvailable);

        public Task<Result<IReadOnlyList<CurrentRateSnapshot>>> GetCurrentRatesAsync(
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result<IReadOnlyList<HistoricalRatePoint>>> GetHistoricalRatesAsync(
            HistoricalRatesRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
