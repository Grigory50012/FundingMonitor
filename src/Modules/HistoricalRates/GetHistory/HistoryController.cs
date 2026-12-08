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
        // An empty "limit=" binds to null: it means the default, never an unlimited read.
        var take = limit ?? MaxHistoryLimit;
        if (take < 1)
            throw new ArgumentOutOfRangeException(nameof(limit), take, "Limit must be at least 1.");
        var (since, until) = (ToUtcOffset(from), ToUtcOffset(to));
        if (since > until)
            throw new ArgumentException("'from' must not be later than 'to'.", nameof(from));

        var query = new HistoricalRatesQuery(
            Symbol.Create(symbol), ExchangeId.ParseList(exchanges),
            since, until, Math.Min(take, MaxHistoryLimit));
        var history = await repository.GetHistoryAsync(query, HttpContext.RequestAborted);
        return Ok(history.Select(rate => new HistoricalFundingRateDto(
            rate.Exchange.Value, rate.Symbol.Value, rate.FundingRate, rate.FundingTime.UtcDateTime)).ToList());
    }

    private static DateTimeOffset? ToUtcOffset(DateTime? value) => value is null
        ? null
        : new DateTimeOffset(DateTime.SpecifyKind(value.Value, DateTimeKind.Utc));
}
