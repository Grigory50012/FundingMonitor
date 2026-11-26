namespace FundingMonitor.ExchangeIntegration.Gateways;

internal sealed partial class OkxExchangeGateway
{
    public override async Task<bool> CheckHealthAsync(
        CancellationToken cancellationToken)
    {
        var result = await ExecuteAsync(
            "GetServerTime",
            async token =>
            {
                var response = await _client.UnifiedApi.ExchangeData.GetServerTimeAsync(token);
                EnsureSuccess(response);
                return true;
            },
            cancellationToken);

        return result.IsSuccess;
    }
}
