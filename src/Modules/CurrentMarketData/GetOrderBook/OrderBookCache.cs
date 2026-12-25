using System.Collections.Concurrent;
using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.DependencyInjection;

namespace FundingMonitor.CurrentMarketData.GetOrderBook;

/// <summary>
/// Reads an order book from the exchange only when asked and keeps it for a second, so several open
/// pages of one pair make one request to the exchange. Concurrent callers share one request.
/// </summary>
public sealed class OrderBookCache(IServiceScopeFactory scopeFactory, TimeProvider timeProvider)
{
    internal static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(1);
    internal static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);

    private readonly ConcurrentDictionary<(ExchangeId Exchange, Symbol Symbol), Entry> _entries = new();

    public Task<Result<OrderBookSnapshot>> GetAsync(ExchangeId exchange, Symbol symbol, CancellationToken cancellationToken)
    {
        var key = (exchange, symbol);
        var now = timeProvider.GetUtcNow();
        RemoveExpired(now);
        var entry = _entries.AddOrUpdate(key,
            _ => Start(exchange, symbol, now),
            (_, current) => current.ExpiresAt > now ? current : Start(exchange, symbol, now));
        return entry.Request.WaitAsync(cancellationToken);
    }

    private Entry Start(ExchangeId exchange, Symbol symbol, DateTimeOffset now) =>
        // Not tied to one caller's cancellation: other callers may be waiting for the same request.
        new(now + Lifetime, new Lazy<Task<Result<OrderBookSnapshot>>>(() => ReadAsync(exchange, symbol)));

    private async Task<Result<OrderBookSnapshot>> ReadAsync(ExchangeId exchange, Symbol symbol)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var module = scope.ServiceProvider.GetRequiredService<IExchangeOrderBookModule>();
        using var timeout = new CancellationTokenSource(RequestTimeout, timeProvider);
        try
        {
            return await module.GetOrderBookAsync(exchange, symbol, timeout.Token);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            // The gateway sees our timeout as its caller giving up; for the page it is an exchange failure.
            return Result<OrderBookSnapshot>.Failure(
                new Error("Exchange.Timeout", "The exchange did not answer in time."));
        }
    }

    private void RemoveExpired(DateTimeOffset now)
    {
        foreach (var (key, entry) in _entries)
            if (entry.ExpiresAt <= now)
                _entries.TryRemove(new KeyValuePair<(ExchangeId, Symbol), Entry>(key, entry));
    }

    private sealed record Entry(DateTimeOffset ExpiresAt, Lazy<Task<Result<OrderBookSnapshot>>> Lazy)
    {
        public Task<Result<OrderBookSnapshot>> Request => Lazy.Value;
    }
}
