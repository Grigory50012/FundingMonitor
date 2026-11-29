using FundingMonitor.CurrentRates.Contracts;
using FundingMonitor.SharedKernel;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace FundingMonitor.CurrentRates.GetCurrentRates;

[ApiController]
[Route("api/v1/[controller]")]
[Produces("application/json")]
public sealed class FundingRatesController(
    ICurrentRatesModule currentRates,
    ILogger<FundingRatesController> logger) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(List<FundingRateDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<List<FundingRateDto>>> GetFundingRates(
        [FromQuery] string? symbol,
        [FromQuery] string? exchanges)
    {
        var selectedExchanges = ExchangeId.ParseList(exchanges);
        var rates = await currentRates.GetCurrentRatesAsync(
            new CurrentRatesQuery(symbol, selectedExchanges),
            HttpContext.RequestAborted);
        logger.LogDebug("Current rates selected: {Count}", rates.Count);
        return Ok(rates.Select(ToDto).ToList());
    }

    private static FundingRateDto ToDto(CurrentRateView rate) => new(
        rate.Exchange.Value,
        rate.Symbol.Value,
        rate.MarkPrice,
        rate.FundingRate ?? 0m,
        rate.Apr,
        rate.FundingIntervalHours is > 0 ? 24 / rate.FundingIntervalHours.Value : 3,
        rate.NextFundingTime?.UtcDateTime,
        ExchangeCatalog.GetTradeUrl(rate.Exchange, rate.Symbol));
}
