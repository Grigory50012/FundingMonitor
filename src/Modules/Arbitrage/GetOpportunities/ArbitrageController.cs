using FundingMonitor.SharedKernel;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace FundingMonitor.Arbitrage.GetOpportunities;

[ApiController]
[Route("api/v1/[controller]")]
[Produces("application/json")]
public sealed class ArbitrageController(GetOpportunitiesHandler handler) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(List<FundingArbitrageDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<List<FundingArbitrageDto>>> GetArbitrageOpportunities(
        [FromQuery] string? symbol = null,
        [FromQuery] string? exchanges = null,
        [FromQuery] decimal? minAprPercent = null,
        [FromQuery] decimal? maxAdversePriceSpreadPercent = null,
        [FromQuery] bool sameFundingIntervalOnly = false)
    {
        if (minAprPercent < 0)
            ModelState.AddModelError(nameof(minAprPercent), "Minimum APR must be non-negative.");
        if (maxAdversePriceSpreadPercent < 0)
            ModelState.AddModelError(nameof(maxAdversePriceSpreadPercent), "Maximum adverse price spread must be non-negative.");
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        var opportunities = await handler.HandleAsync(
            new GetOpportunitiesQuery(symbol, ExchangeId.ParseList(exchanges), minAprPercent,
                maxAdversePriceSpreadPercent, sameFundingIntervalOnly),
            HttpContext.RequestAborted);
        return Ok(opportunities);
    }
}
