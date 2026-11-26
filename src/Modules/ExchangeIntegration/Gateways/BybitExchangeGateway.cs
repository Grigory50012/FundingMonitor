using Bybit.Net.Clients;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Logging;

namespace FundingMonitor.ExchangeIntegration.Gateways;

internal sealed partial class BybitExchangeGateway : BaseExchangeGateway
{
    private readonly BybitRestClient _client;

    public BybitExchangeGateway(
        BybitRestClient client,
        SymbolNormalizer symbolNormalizer,
        TimeProvider timeProvider,
        ILogger<BybitExchangeGateway> logger)
        : base(symbolNormalizer, timeProvider, logger)
    {
        _client = client;
    }

    public override ExchangeId Exchange => ExchangeId.Parse("Bybit");
}
