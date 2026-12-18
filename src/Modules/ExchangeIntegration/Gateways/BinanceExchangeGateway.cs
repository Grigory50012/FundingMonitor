using Binance.Net.Clients;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Logging;

namespace FundingMonitor.ExchangeIntegration.Gateways;

internal sealed partial class BinanceExchangeGateway : BaseExchangeGateway
{
    private readonly BinanceRestClient _client;
    private readonly BinanceMarketDataCache _cache;
    private readonly InstrumentCatalogCache _instruments;

    public BinanceExchangeGateway(
        BinanceRestClient client,
        BinanceMarketDataCache cache,
        InstrumentCatalogCache instruments,
        TimeProvider timeProvider,
        ILogger<BinanceExchangeGateway> logger)
        : base(timeProvider, logger)
    {
        _client = client;
        _cache = cache;
        _instruments = instruments;
    }

    public override ExchangeId Exchange { get; } = ExchangeId.Parse("Binance");
}
