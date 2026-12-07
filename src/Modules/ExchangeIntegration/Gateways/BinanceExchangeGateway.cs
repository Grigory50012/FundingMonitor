using Binance.Net.Clients;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Logging;

namespace FundingMonitor.ExchangeIntegration.Gateways;

internal sealed partial class BinanceExchangeGateway : BaseExchangeGateway
{
    private readonly BinanceRestClient _client;
    private readonly BinanceLiquidityCache _liquidity;

    public BinanceExchangeGateway(
        BinanceRestClient client,
        BinanceLiquidityCache liquidity,
        TimeProvider timeProvider,
        ILogger<BinanceExchangeGateway> logger)
        : base(timeProvider, logger)
    {
        _client = client;
        _liquidity = liquidity;
    }

    public override ExchangeId Exchange { get; } = ExchangeId.Parse("Binance");
}
