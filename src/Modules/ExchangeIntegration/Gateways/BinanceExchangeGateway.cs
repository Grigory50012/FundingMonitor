using Binance.Net.Clients;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Logging;

namespace FundingMonitor.ExchangeIntegration.Gateways;

internal sealed partial class BinanceExchangeGateway : BaseExchangeGateway
{
    private readonly BinanceRestClient _client;
    private readonly BinanceMarketDataCache _cache;

    public BinanceExchangeGateway(
        BinanceRestClient client,
        BinanceMarketDataCache cache,
        TimeProvider timeProvider,
        ILogger<BinanceExchangeGateway> logger)
        : base(timeProvider, logger)
    {
        _client = client;
        _cache = cache;
    }

    public override ExchangeId Exchange { get; } = ExchangeId.Parse("Binance");
}
