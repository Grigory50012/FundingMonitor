using Binance.Net.Clients;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Logging;

namespace FundingMonitor.ExchangeIntegration.Gateways;

internal sealed partial class BinanceExchangeGateway : BaseExchangeGateway
{
    private readonly BinanceRestClient _client;

    public BinanceExchangeGateway(
        BinanceRestClient client,
        TimeProvider timeProvider,
        ILogger<BinanceExchangeGateway> logger)
        : base(timeProvider, logger)
    {
        _client = client;
    }

    public override ExchangeId Exchange => ExchangeId.Parse("Binance");
}
