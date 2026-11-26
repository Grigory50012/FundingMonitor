using FundingMonitor.SharedKernel;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace FundingMonitor.HistoricalRates.GetAprStats;

[ApiController]
[Route("api/v1/History/apr-stats")]
[Tags("History")]
public sealed class AprStatsController(AprStatsService aprStats) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(List<AprPeriodStatsDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<List<AprPeriodStatsDto>>> GetAprStats(
        [FromQuery] string symbol,
        [FromQuery] string? exchanges)
    {
        if (string.IsNullOrWhiteSpace(symbol))
            throw new ArgumentException("Symbol is required", nameof(symbol));
        var contractSymbol = symbol.Contains('-', StringComparison.Ordinal) ? symbol : $"{symbol}-USDT";
        var periods = await aprStats.GetAprStatsAsync(
            Symbol.Create(contractSymbol), HistoryExchangeFilter.Parse(exchanges), HttpContext.RequestAborted);
        return Ok(periods.Select(period => new AprPeriodStatsDto(
            period.Exchange.Value, period.Period, period.Days, period.Apr,
            period.TotalFundingRatePercent, period.PaymentsCount, period.AvgFundingRatePercent)).ToList());
    }
}
