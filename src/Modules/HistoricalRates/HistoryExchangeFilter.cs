using FundingMonitor.SharedKernel;

namespace FundingMonitor.HistoricalRates;

internal static class HistoryExchangeFilter
{
    public static IReadOnlyCollection<ExchangeId>? Parse(string? exchanges)
    {
        if (string.IsNullOrWhiteSpace(exchanges))
            return null;

        return exchanges.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(exchange => ParseExchange(exchange.Trim()))
            .ToArray();
    }

    private static ExchangeId ParseExchange(string exchangeName)
    {
        try
        {
            return ExchangeId.Parse(exchangeName);
        }
        catch (ArgumentException)
        {
            throw new ArgumentException(
                $"Invalid exchange name: '{exchangeName}'. Valid values: Binance, Bybit, OKX");
        }
    }
}
