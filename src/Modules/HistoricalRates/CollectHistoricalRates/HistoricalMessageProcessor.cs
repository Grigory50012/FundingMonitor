using System.Diagnostics;
using System.Net;
using System.Text.Json;
using FundingMonitor.CurrentMarketData.Contracts;
using FundingMonitor.Messaging;
using FundingMonitor.Messaging.Abstractions;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FundingMonitor.HistoricalRates.CollectHistoricalRates;

internal sealed class HistoricalMessageProcessor(
    HistoricalRatesCollector collector,
    IMessagePublisher publisher,
    TimeProvider timeProvider,
    IOptions<HistoricalDataCollectionOptions> options,
    ILogger<HistoricalMessageProcessor> logger)
{
    public async Task<HistoricalMessageDisposition> ProcessMalformedAsync(
        ExchangeId exchange,
        ReadOnlyMemory<byte> originalBody,
        string? originalMessageId,
        Exception exception,
        CancellationToken cancellationToken)
    {
        using var logScope = logger.BeginScope(new Dictionary<string, object?>
        {
            ["EventId"] = originalMessageId, ["Exchange"] = exchange.Value
        });
        var messageId = Guid.TryParse(originalMessageId, out var parsedMessageId)
            ? parsedMessageId
            : Guid.NewGuid();
        var payload = new MalformedHistoricalMessage(
            originalMessageId,
            Convert.ToBase64String(originalBody.Span),
            exception.GetType().FullName ?? exception.GetType().Name,
            Truncate(exception.Message));
        var envelope = new MessageEnvelope<MalformedHistoricalMessage>(
            messageId,
            messageId,
            timeProvider.GetUtcNow(),
            "historical-rate.malformed",
            1,
            payload);
        var headers = new Dictionary<string, object?>
        {
            ["x-original-exchange"] = exchange.Value,
            ["x-last-error-type"] = payload.ErrorType,
            ["x-last-error-message"] = payload.ErrorMessage
        };

        try
        {
            var result = await publisher.PublishAsync(
                RabbitMqTopology.ExchangeName,
                RabbitMqTopology.DeadRoutingKey,
                envelope,
                headers,
                cancellationToken);
            if (!result.Confirmed || result.Returned)
            {
                logger.LogWarning("Malformed message DLQ publication was not confirmed; original remains unacked");
                return HistoricalMessageDisposition.LeaveUnacked;
            }

            logger.LogError("Malformed historical message sent to DLQ; reason {ErrorType}", exception.GetType().Name);
            return HistoricalMessageDisposition.Ack;
        }
        catch (Exception publishException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(
                publishException,
                "Malformed historical message {MessageId} was not dead-lettered",
                originalMessageId);
            return HistoricalMessageDisposition.LeaveUnacked;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return HistoricalMessageDisposition.LeaveUnacked;
        }
    }

    public async Task<HistoricalMessageDisposition> ProcessAsync(
        FundingRateChangedIntegrationEvent integrationEvent,
        int retryCount,
        CancellationToken stoppingToken)
    {
        using var logScope = logger.BeginScope(new Dictionary<string, object?>
        {
            ["EventId"] = integrationEvent.EventId, ["Exchange"] = integrationEvent.Exchange.Value,
            ["Symbol"] = integrationEvent.Symbol.Value, ["Attempt"] = retryCount + 1
        });
        var started = Stopwatch.GetTimestamp();
        try
        {
            await collector.CollectAsync(integrationEvent.Exchange, integrationEvent.Symbol, stoppingToken);
            logger.LogInformation("Historical collection completed in {DurationMs} ms", Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            return HistoricalMessageDisposition.Ack;
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            return HistoricalMessageDisposition.LeaveUnacked;
        }
        catch (Exception exception)
        {
            if (IsPermanentFailure(exception) || retryCount >= options.Value.MaxRetries)
                return await PublishCopyAsync(
                    integrationEvent, retryCount, true, exception, stoppingToken);

            logger.LogWarning(exception, "Historical collection failed; retry {NextAttempt} scheduled", retryCount + 2);
            try
            {
                await Task.Delay(
                    TimeSpan.FromSeconds(options.Value.RetryDelaySeconds), timeProvider, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return HistoricalMessageDisposition.LeaveUnacked;
            }
            return await PublishCopyAsync(
                integrationEvent, retryCount + 1, false, exception, stoppingToken);
        }
    }

    private static bool IsPermanentFailure(Exception exception) => exception switch
    {
        JsonException => true,
        HttpRequestException { StatusCode: { } status } =>
            (int)status is >= 400 and < 500 &&
            status is not (HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests),
        HistoricalRatesCollector.ExchangeRequestException exchangeFailure =>
            exchangeFailure.Error.Code is "Exchange.Authentication" or "Exchange.GeoRestricted" ||
            exchangeFailure.Error.Type == ErrorType.Validation,
        _ => false
    };

    private async Task<HistoricalMessageDisposition> PublishCopyAsync(
        FundingRateChangedIntegrationEvent integrationEvent,
        int retryCount,
        bool deadLetter,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var envelope = new MessageEnvelope<FundingRateChangedIntegrationEvent>(
            integrationEvent.EventId,
            integrationEvent.EventId,
            integrationEvent.OccurredOnUtc,
            FundingRateChangedIntegrationEvent.MessageType,
            FundingRateChangedIntegrationEvent.MessageVersion,
            integrationEvent);
        var headers = new Dictionary<string, object?>
        {
            ["x-retry-count"] = retryCount,
            ["x-last-error-type"] = exception.GetType().FullName,
            ["x-last-error-message"] = Truncate(exception.Message)
        };
        MessagePublishResult result;
        try
        {
            result = await publisher.PublishAsync(
                RabbitMqTopology.ExchangeName,
                deadLetter
                    ? RabbitMqTopology.DeadRoutingKey
                    : RabbitMqTopology.GetRoutingKey(integrationEvent.Exchange),
                envelope,
                headers,
                cancellationToken);
        }
        catch (Exception publishException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(publishException, "Replacement for event {EventId} was not published; original remains unacked", integrationEvent.EventId);
            return HistoricalMessageDisposition.LeaveUnacked;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return HistoricalMessageDisposition.LeaveUnacked;
        }

        if (!result.Confirmed || result.Returned)
        {
            logger.LogWarning("Replacement publication was not confirmed; original message remains unacked");
            return HistoricalMessageDisposition.LeaveUnacked;
        }
        if (deadLetter)
            logger.LogError(exception, "Historical collection failed; event sent to DLQ");
        return HistoricalMessageDisposition.Ack;
    }

    private static string Truncate(string value) => value[..Math.Min(value.Length, 1000)];
}
