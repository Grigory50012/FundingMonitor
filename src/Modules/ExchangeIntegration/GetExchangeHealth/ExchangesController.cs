using FundingMonitor.ExchangeIntegration.Gateways;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace FundingMonitor.ExchangeIntegration.GetExchangeHealth;

[ApiController]
[Route("api/v1/exchanges")]
public sealed class ExchangesController(IEnumerable<IExchangeGateway> gateways) : ControllerBase
{
    [HttpGet("health")]
    [ProducesResponseType(typeof(Dictionary<string, bool>), StatusCodes.Status200OK)]
    public async Task<ActionResult<Dictionary<string, bool>>> GetHealth(
        CancellationToken cancellationToken)
    {
        var checks = gateways.Select(async gateway =>
            (Exchange: gateway.Exchange.Value, IsAvailable: await gateway.CheckHealthAsync(cancellationToken)));
        var results = await Task.WhenAll(checks);
        return Ok(results
            .OrderBy(result => result.Exchange, StringComparer.Ordinal)
            .ToDictionary(
                result => result.Exchange,
                result => result.IsAvailable,
                StringComparer.Ordinal));
    }
}
