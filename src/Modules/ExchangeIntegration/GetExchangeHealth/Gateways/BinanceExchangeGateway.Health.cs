namespace FundingMonitor.ExchangeIntegration.Gateways;

internal sealed partial class BinanceExchangeGateway
{
    public override async Task<bool> CheckHealthAsync(
        CancellationToken cancellationToken)
    {
        var result = await ExecuteAsync(
            "Ping",
            async token =>
            {
                var response = await _client.UsdFuturesApi.ExchangeData.PingAsync(token);
                EnsureSuccess(response);
                return true;
            },
            cancellationToken);

        return result.IsSuccess;
    }
}
