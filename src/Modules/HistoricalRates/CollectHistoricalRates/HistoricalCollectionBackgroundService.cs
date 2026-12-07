using System.Text.Json;
using FundingMonitor.CurrentMarketData.Contracts;
using FundingMonitor.Messaging;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace FundingMonitor.HistoricalRates.CollectHistoricalRates;

internal sealed class HistoricalCollectionBackgroundService(
    RabbitMqConnection connection,
    IServiceScopeFactory scopeFactory,
    IOptions<HistoricalDataCollectionOptions> options,
    ILogger<HistoricalCollectionBackgroundService> logger) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var workers = ExchangeId.Supported.SelectMany(exchange =>
            Enumerable.Range(1, Math.Max(0, options.Value.GetConcurrency(exchange)))
                .Select(worker => RunWorkerAsync(exchange, $"{exchange.Value.ToLowerInvariant()}-{worker}", stoppingToken)));
        return Task.WhenAll(workers);
    }

    private async Task RunWorkerAsync(
        ExchangeId exchange,
        string workerId,
        CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunChannelAsync(exchange, workerId, stoppingToken);
                // A message left unacked is redelivered at once; the pause keeps a persistent
                // failure (for example, an unconfirmed DLQ publication) from becoming a hot loop.
                await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "Historical worker {WorkerId} disconnected from {Exchange}; reconnecting in 5 seconds", workerId, exchange.Value);
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }

    private async Task RunChannelAsync(
        ExchangeId exchange,
        string workerId,
        CancellationToken stoppingToken)
    {
        var rabbitConnection = await connection.GetAsync(stoppingToken);
        await using var channel = await rabbitConnection.CreateChannelAsync(cancellationToken: stoppingToken);
        await channel.BasicQosAsync(0, 1, false, stoppingToken);
        var restartRequested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        channel.ChannelShutdownAsync += (_, _) => RequestRestartAsync();
        var consumer = new AsyncEventingBasicConsumer(channel);
        // basic.cancel (for example, queue deletion) does not necessarily close the channel.
        consumer.UnregisteredAsync += (_, _) => RequestRestartAsync();
        consumer.ReceivedAsync += (_, delivery) =>
            HandleDeliveryAsync(channel, delivery, exchange, workerId, restartRequested, stoppingToken);

        await channel.BasicConsumeAsync(
            queue: RabbitMqTopology.GetQueueName(exchange),
            autoAck: false,
            consumerTag: workerId,
            noLocal: false,
            exclusive: false,
            arguments: null,
            consumer: consumer,
            cancellationToken: stoppingToken);
        logger.LogDebug("Historical worker {WorkerId} subscribed to {Exchange}", workerId, exchange.Value);
        await restartRequested.Task.WaitAsync(stoppingToken);
        if (!stoppingToken.IsCancellationRequested)
            logger.LogWarning("Historical worker {WorkerId} on {Exchange} restarting after channel or consumer interruption", workerId, exchange.Value);

        Task RequestRestartAsync()
        {
            restartRequested.TrySetResult();
            return Task.CompletedTask;
        }
    }

    private async Task HandleDeliveryAsync(
        IChannel channel,
        BasicDeliverEventArgs delivery,
        ExchangeId exchange,
        string workerId,
        TaskCompletionSource restartRequested,
        CancellationToken stoppingToken)
    {
        using var logScope = logger.BeginScope(new Dictionary<string, object?>
        {
            ["WorkerId"] = workerId, ["Exchange"] = exchange.Value,
            ["EventId"] = delivery.BasicProperties.MessageId
        });
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var processor = scope.ServiceProvider.GetRequiredService<HistoricalMessageProcessor>();
            var disposition = await DispatchMessageAsync(processor, delivery, exchange, stoppingToken);
            if (disposition == HistoricalMessageDisposition.Ack)
                await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, CancellationToken.None);
            else
                restartRequested.TrySetResult();
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            restartRequested.TrySetResult();
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Historical worker {WorkerId} left message unacked; restarting consumer", workerId);
            restartRequested.TrySetResult();
        }
    }

    private static Task<HistoricalMessageDisposition> DispatchMessageAsync(
        HistoricalMessageProcessor processor,
        BasicDeliverEventArgs delivery,
        ExchangeId exchange,
        CancellationToken stoppingToken)
    {
        (FundingRateChangedIntegrationEvent Event, int RetryCount) message;
        try
        {
            message = ReadMessage(delivery, exchange);
        }
        catch (Exception exception)
        {
            return processor.ProcessMalformedAsync(
                exchange, delivery.Body, delivery.BasicProperties.MessageId, exception, stoppingToken);
        }

        return processor.ProcessAsync(message.Event, message.RetryCount, stoppingToken);
    }

    private static (FundingRateChangedIntegrationEvent Event, int RetryCount) ReadMessage(
        BasicDeliverEventArgs delivery,
        ExchangeId exchange)
    {
        var envelope = MessagingJson.Deserialize<MessageEnvelope<FundingRateChangedIntegrationEvent>>(delivery.Body.Span)
            ?? throw new JsonException("Message envelope is empty.");
        var integrationEvent = envelope.Payload;
        if (envelope.MessageId == Guid.Empty || integrationEvent is null ||
            integrationEvent.EventId != envelope.MessageId || integrationEvent.Exchange != exchange ||
            envelope.MessageType != FundingRateChangedIntegrationEvent.MessageType ||
            envelope.Version != FundingRateChangedIntegrationEvent.MessageVersion)
            throw new JsonException("Message envelope violates queue invariants.");

        return (integrationEvent, ReadRetryCount(delivery.BasicProperties.Headers));
    }

    private static int ReadRetryCount(IDictionary<string, object?>? headers)
    {
        if (headers is null || !headers.TryGetValue("x-retry-count", out var value))
            return 0;
        return value switch
        {
            byte number => number,
            short number => number,
            int number => number,
            long number => checked((int)number),
            _ => 0
        };
    }
}
