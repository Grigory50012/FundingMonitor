using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Logging;
using OKX.Net.Clients;

namespace FundingMonitor.ExchangeIntegration.Gateways;

internal sealed partial class OkxExchangeGateway : BaseExchangeGateway
{
    private readonly OKXRestClient _client;

    public OkxExchangeGateway(
        OKXRestClient client,
        SymbolNormalizer symbolNormalizer,
        TimeProvider timeProvider,
        ILogger<OkxExchangeGateway> logger)
        : base(symbolNormalizer, timeProvider, logger)
    {
        _client = client;
    }

    public override ExchangeId Exchange => ExchangeId.Parse("OKX");
}
