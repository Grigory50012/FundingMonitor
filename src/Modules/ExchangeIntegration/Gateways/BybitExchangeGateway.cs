using System.Text.Json;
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

    protected override string? ReadUpstreamCode(string? body)
    {
        if (string.IsNullOrEmpty(body))
            return null;

        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind == JsonValueKind.Object &&
                document.RootElement.TryGetProperty("retCode", out var code) &&
                code.ValueKind is JsonValueKind.Number or JsonValueKind.String)
                return code.ToString();
        }
        catch (JsonException)
        {
            return null;
        }

        return null;
    }

    protected override bool IsRateLimitCode(string? code) => code == "10006";
}
