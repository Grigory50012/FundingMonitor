using Bybit.Net.Clients;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Logging;

namespace FundingMonitor.ExchangeIntegration.Gateways;

internal sealed partial class BybitExchangeGateway : BaseExchangeGateway
{
    private readonly BybitRestClient _client;
    private readonly InstrumentCatalogCache _instruments;
    private readonly BybitForecastHold _forecasts;

    public BybitExchangeGateway(
        BybitRestClient client,
        InstrumentCatalogCache instruments,
        BybitForecastHold forecasts,
        TimeProvider timeProvider,
        ILogger<BybitExchangeGateway> logger)
        : base(timeProvider, logger)
    {
        _client = client;
        _instruments = instruments;
        _forecasts = forecasts;
    }

    public override ExchangeId Exchange { get; } = ExchangeId.Parse("Bybit");

    protected override bool IsRateLimitCode(string? code) => code == "10006";
}
