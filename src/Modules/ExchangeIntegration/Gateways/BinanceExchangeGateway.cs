using Binance.Net.Clients;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Logging;

namespace FundingMonitor.ExchangeIntegration.Gateways;

internal sealed partial class BinanceExchangeGateway : BaseExchangeGateway
{
    private readonly BinanceRestClient _client;
    private readonly BinanceOpenInterestCache _openInterest;

    public BinanceExchangeGateway(
        BinanceRestClient client,
        BinanceOpenInterestCache openInterest,
        TimeProvider timeProvider,
        ILogger<BinanceExchangeGateway> logger)
        : base(timeProvider, logger)
    {
        _client = client;
        _openInterest = openInterest;
    }

    public override ExchangeId Exchange => ExchangeId.Parse("Binance");
}
