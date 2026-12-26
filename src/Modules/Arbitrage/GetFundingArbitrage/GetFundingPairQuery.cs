using FundingMonitor.CurrentMarketData.Contracts;
using FundingMonitor.SharedKernel;

namespace FundingMonitor.Arbitrage.GetFundingArbitrage;

/// <summary>
/// One pair with fixed sides. The leg symbols are optional: they pick the legs when an exchange lists
/// the coin under more than one symbol.
/// </summary>
internal sealed record GetFundingPairQuery(
    Symbol Symbol,
    ExchangeId ShortExchange,
    ExchangeId LongExchange,
    Symbol? ShortSymbol = null,
    Symbol? LongSymbol = null)
{
    internal bool Matches(ArbitragePair pair) =>
        (Is(pair.A, ShortExchange, ShortSymbol) && Is(pair.B, LongExchange, LongSymbol)) ||
        (Is(pair.B, ShortExchange, ShortSymbol) && Is(pair.A, LongExchange, LongSymbol));

    private static bool Is(CurrentMarketDataView leg, ExchangeId exchange, Symbol? symbol) =>
        leg.Exchange == exchange && (symbol is not { } expected || leg.Symbol == expected);
}
