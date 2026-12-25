using System.Diagnostics;
using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Logging;

namespace FundingMonitor.ExchangeIntegration.Gateways;

internal abstract partial class BaseExchangeGateway : IExchangeGateway
{
    protected readonly ILogger Logger;

    protected BaseExchangeGateway(
        TimeProvider timeProvider,
        ILogger logger)
    {
        TimeProvider = timeProvider;
        Logger = logger;
    }

    public abstract ExchangeId Exchange { get; }

    protected TimeProvider TimeProvider { get; }

    public abstract Task<Result<IReadOnlyList<CurrentRateSnapshot>>> GetCurrentRatesAsync(
        CancellationToken cancellationToken);

    public abstract Task<Result<IReadOnlyList<HistoricalRatePoint>>> GetHistoricalRatesAsync(
        HistoricalRatesRequest request,
        CancellationToken cancellationToken);

    protected async Task<Result<T>> ExecuteAsync<T>(
        string operation,
        Func<CancellationToken, Task<T>> action,
        CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        try
        {
            var value = await action(cancellationToken);
            Logger.LogDebug("Exchange {Exchange} operation {Operation} completed in {DurationMs} ms",
                Exchange.Value, operation, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            return Result<T>.Success(value);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (cancellationToken.IsCancellationRequested)
        {
            // The SDK reports a request aborted by the caller (for example on shutdown) as a failed
            // result, not as an exception: it is a cancellation, not an exchange error.
            throw new OperationCanceledException("The exchange request was cancelled.", exception, cancellationToken);
        }
        catch (Exception exception)
        {
            var failure = ExchangeFailure.From(exception, IsRateLimitCode);
            Logger.LogWarning(
                failure.Unexpected ? exception : null,
                "Exchange {Exchange} {Operation} failed: {ErrorCode}; HTTP {HttpStatusCode}; {Reason}",
                Exchange.Value, operation, failure.Code, (int?)failure.StatusCode, failure.Reason);
            return Result<T>.Failure(new Error(failure.Code, "The exchange request could not be completed."));
        }
    }

    protected void EnsureSuccess<T>(CryptoExchange.Net.Objects.HttpResult<T> result)
    {
        if (result.Success) return;
        var message = result.Error?.Message ?? "Unknown upstream error";
        // Use the captured response only to identify a known CDN denial; never log the body.
        if (ExchangeFailure.IsGeoBlock(result.OriginalData ?? ""))
            message = "CloudFront or exchange blocked access from your country";
        throw new ExchangeGatewayFailureException(message, result.Error?.ErrorCode, result.Error?.Exception)
        {
            StatusCode = result.ResponseStatusCode,
            SourceErrorType = result.Error?.ErrorType
        };
    }

    protected virtual bool IsRateLimitCode(string? code) => false;

    protected static DateTimeOffset AsUtc(DateTime value)
    {
        var utc = value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
        };
        return new DateTimeOffset(utc);
    }
}
