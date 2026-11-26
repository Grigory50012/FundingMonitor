using FundingMonitor.HistoricalRates.Infrastructure.Persistence;
using FundingMonitor.HistoricalRates.Persistence;
using FundingMonitor.SharedKernel;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace FundingMonitor.HistoricalRates.GetHistory;

[ApiController]
[Route("api/v1/[controller]")]
public sealed class HistoryController : ControllerBase
{
    private const int MaxHistoryLimit = 1000;

    [HttpGet]
    [ProducesResponseType(typeof(List<HistoricalFundingRateDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<List<HistoricalFundingRateDto>>> GetHistory(
        [FromServices] IHistoricalRatesRepository repository,
        [FromQuery] string symbol,
        [FromQuery] string? exchanges,
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] int? limit = MaxHistoryLimit)
    {
        if (string.IsNullOrWhiteSpace(symbol))
            throw new ArgumentException("Symbol is required", nameof(symbol));

        var query = new HistoricalRatesQuery(
            Symbol.Create(symbol), HistoryExchangeFilter.Parse(exchanges),
            ToUtcOffset(from), ToUtcOffset(to), limit > MaxHistoryLimit ? MaxHistoryLimit : limit);
        var history = await repository.GetHistoryAsync(query, HttpContext.RequestAborted);
        return Ok(history.Select(rate => new HistoricalFundingRateDto(
            rate.Exchange.Value, rate.Symbol.Value, rate.FundingRate, rate.FundingTime.UtcDateTime)).ToList());
    }

    private static DateTimeOffset? ToUtcOffset(DateTime? value) => value is null
        ? null
        : new DateTimeOffset(DateTime.SpecifyKind(value.Value, DateTimeKind.Utc));
}
