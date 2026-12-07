using Microsoft.Extensions.Logging;
using System.Net;
using System.Text.Json;
using FundingMonitor.CurrentRates.Contracts;
using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.HistoricalRates.CollectHistoricalRates;
using FundingMonitor.HistoricalRates.Persistence;
using FundingMonitor.Messaging;
using FundingMonitor.Messaging.Abstractions;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace FundingMonitor.HistoricalRates.UnitTests;

public sealed class HistoricalMessageProcessorTests
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(1);
    private readonly FakeTimeProvider timeProvider = new();

    [Theory]
    [MemberData(nameof(RetryableFailures))]
    public async Task ProcessAsync_RetryableFailure_PublishesConfirmedRetryBeforeAck(Exception failure)
    {
        var publisher = new RecordingPublisher();
        var processor = CreateProcessor(failure, publisher);

        var cancellationToken = TestContext.Current.CancellationToken;
        var processing = processor.ProcessAsync(Event, 0, cancellationToken);
        timeProvider.Advance(RetryDelay - TimeSpan.FromMilliseconds(1));
        Assert.False(processing.IsCompleted);
        Assert.Empty(publisher.Messages);

        timeProvider.Advance(TimeSpan.FromMilliseconds(1));
        var result = await processing.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);

        Assert.Equal(HistoricalMessageDisposition.Ack, result);
        var sent = Assert.Single(publisher.Messages);
        Assert.Equal("funding-rate.changed.binance", sent.RoutingKey);
        Assert.Equal(Event.EventId, sent.MessageId);
        Assert.Equal(1, sent.Headers["x-retry-count"]);
    }

    public static TheoryData<Exception> RetryableFailures => new()
    {
        new TimeoutException(),
        new OperationCanceledException(),
        new HttpRequestException(),
        new HttpRequestException(null, null, HttpStatusCode.RequestTimeout),
        new HttpRequestException(null, null, HttpStatusCode.TooManyRequests),
        new HttpRequestException(null, null, HttpStatusCode.ServiceUnavailable),
        new HistoricalRatesCollector.ExchangeRequestException(new Error("Exchange.RateLimited", "Busy", ErrorType.Unavailable)),
        new HistoricalRatesCollector.ExchangeRequestException(new Error("Exchange.UpstreamUnavailable", "Unavailable", ErrorType.Unavailable)),
        new HistoricalRatesCollector.ExchangeRequestException(new Error("Exchange.Timeout", "Timeout", ErrorType.Timeout))
    };

    [Fact]
    public async Task ProcessAsync_CollectionCanceledOnShutdown_LeavesOriginalUnacked()
    {
        var publisher = new RecordingPublisher();
        var processor = CreateProcessor(new OperationCanceledException(), publisher);
        using var stopping = new CancellationTokenSource();
        stopping.Cancel();

        var result = await processor.ProcessAsync(Event, retryCount: 3, stopping.Token);

        Assert.Equal(HistoricalMessageDisposition.LeaveUnacked, result);
        Assert.Empty(publisher.Messages);
    }

    [Fact]
    public async Task ProcessAsync_StoppedDuringRetryDelay_LeavesOriginalUnacked()
    {
        var publisher = new RecordingPublisher();
        var processor = CreateProcessor(new TimeoutException(), publisher);
        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var processing = processor.ProcessAsync(Event, 0, stopping.Token);
        Assert.False(processing.IsCompleted);

        stopping.Cancel();

        Assert.Equal(HistoricalMessageDisposition.LeaveUnacked,
            await processing.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        Assert.Empty(publisher.Messages);
    }

    [Theory]
    [MemberData(nameof(PermanentFailures))]
    public async Task ProcessAsync_PermanentFailure_PublishesConfirmedDeadLetterBeforeAck(Exception failure)
    {
        var publisher = new RecordingPublisher();
        var processor = CreateProcessor(failure, publisher);

        var cancellationToken = TestContext.Current.CancellationToken;
        var result = await processor.ProcessAsync(Event, 0, cancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);

        Assert.Equal(HistoricalMessageDisposition.Ack, result);
        Assert.Equal(RabbitMqTopology.DeadRoutingKey, Assert.Single(publisher.Messages).RoutingKey);
    }

    public static TheoryData<Exception> PermanentFailures => new()
    {
        new JsonException(),
        new HttpRequestException(null, null, HttpStatusCode.BadRequest),
        new HistoricalRatesCollector.ExchangeRequestException(new Error("Exchange.InvalidRequest", "Invalid request", ErrorType.Validation)),
        new HistoricalRatesCollector.ExchangeRequestException(new Error("Exchange.Authentication", "Authentication failed", ErrorType.Unavailable)),
        new HistoricalRatesCollector.ExchangeRequestException(new Error("Exchange.GeoRestricted", "Region restricted", ErrorType.Unavailable))
    };

    [Fact]
    public async Task ProcessAsync_RetryNotConfirmed_LeavesOriginalUnacked()
    {
        var publisher = new RecordingPublisher
        {
            Result = new MessagePublishResult(false, false, "nack")
        };
        var processor = CreateProcessor(new TimeoutException(), publisher);
        var cancellationToken = TestContext.Current.CancellationToken;
        var processing = processor.ProcessAsync(Event, 0, cancellationToken);
        timeProvider.Advance(RetryDelay);

        Assert.Equal(
            HistoricalMessageDisposition.LeaveUnacked,
            await processing.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken));
    }

    [Fact]
    public async Task ProcessMalformedAsync_ConfirmedDeadLetter_ReturnsAckAndPreservesOriginalBody()
    {
        var publisher = new RecordingPublisher();
        var processor = CreateProcessor(new InvalidOperationException(), publisher);
        var body = "{"u8.ToArray();

        var result = await processor.ProcessMalformedAsync(
            ExchangeId.Parse("Binance"),
            body,
            "not-a-guid",
            new JsonException("Invalid JSON"),
            TestContext.Current.CancellationToken);

        Assert.Equal(HistoricalMessageDisposition.Ack, result);
        var sent = Assert.Single(publisher.Messages);
        Assert.Equal(RabbitMqTopology.DeadRoutingKey, sent.RoutingKey);
        var payload = Assert.IsType<MalformedHistoricalMessage>(sent.Payload);
        Assert.Equal(timeProvider.GetUtcNow(), sent.OccurredOnUtc);
        Assert.Equal(Convert.ToBase64String(body), payload.OriginalBodyBase64);
        Assert.Equal("not-a-guid", payload.OriginalMessageId);
    }

    [Fact]
    public async Task ProcessMalformedAsync_UnconfirmedDeadLetter_LeavesOriginalUnacked()
    {
        var publisher = new RecordingPublisher
        {
            Result = new MessagePublishResult(false, false, "nack")
        };
        var processor = CreateProcessor(new InvalidOperationException(), publisher);

        var result = await processor.ProcessMalformedAsync(
            ExchangeId.Parse("Binance"),
            "bad"u8.ToArray(),
            null,
            new JsonException("Invalid JSON"),
            TestContext.Current.CancellationToken);

        Assert.Equal(HistoricalMessageDisposition.LeaveUnacked, result);
    }

    private HistoricalMessageProcessor CreateProcessor(
        Exception collectionFailure,
        IMessagePublisher publisher,
        ILogger<HistoricalMessageProcessor>? logger = null)
    {
        var options = Options.Create(new HistoricalDataCollectionOptions
        {
            MaxRetries = 3,
            RetryDelaySeconds = (int)RetryDelay.TotalSeconds
        });
        var collector = new HistoricalRatesCollector(
            new FailingMarketData(collectionFailure), new UnusedRepository(),
            options, timeProvider);
        return new HistoricalMessageProcessor(
            collector, publisher, timeProvider, options, logger ?? NullLogger<HistoricalMessageProcessor>.Instance);
    }

    [Theory]
    [InlineData(0, LogLevel.Warning)]
    [InlineData(3, LogLevel.Error)]
    public async Task Processing_failure_logs_retry_or_confirmed_dead_letter(int retries, LogLevel expected)
    {
        var logger = new CapturingLogger();
        var processor = CreateProcessor(new TimeoutException(), new RecordingPublisher(), logger);
        var cancellationToken = TestContext.Current.CancellationToken;
        var processing = processor.ProcessAsync(Event, retries, cancellationToken);
        timeProvider.Advance(RetryDelay);
        await processing.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
        Assert.Contains(expected, logger.Levels);
    }

    [Fact]
    public async Task Malformed_unconfirmed_publication_is_visible_without_payload()
    {
        var logger = new CapturingLogger();
        var processor = CreateProcessor(new TimeoutException(),
            new RecordingPublisher { Result = new MessagePublishResult(false, false, "nack") }, logger);
        var disposition = await processor.ProcessMalformedAsync(Event.Exchange, "secret-body"u8.ToArray(),
            Event.EventId.ToString(), new JsonException("invalid"), TestContext.Current.CancellationToken);
        Assert.Equal(HistoricalMessageDisposition.LeaveUnacked, disposition);
        Assert.Contains(LogLevel.Warning, logger.Levels);
        Assert.DoesNotContain(LogLevel.Error, logger.Levels);
    }

    private sealed class CapturingLogger : ILogger<HistoricalMessageProcessor>
    {
        public List<LogLevel> Levels { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => true;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? exception, Func<TState, Exception?, string> formatter) => Levels.Add(level);
    }

    private static FundingRateChangedIntegrationEvent Event => new(
        Guid.Parse("40000000-0000-0000-0000-000000000001"),
        DateTimeOffset.UtcNow,
        ExchangeId.Parse("Binance"),
        Symbol.Create("BTC-USDT"),
        DateTimeOffset.UtcNow.AddHours(8));

    private sealed class FailingMarketData(Exception exception) : IExchangeMarketDataModule
    {
        public Task<Result<IReadOnlyList<HistoricalRatePoint>>> GetHistoricalRatesAsync(
            HistoricalRatesRequest request, CancellationToken cancellationToken) =>
            Task.FromException<Result<IReadOnlyList<HistoricalRatePoint>>>(exception);

        public Task<Result<IReadOnlyList<CurrentRateSnapshot>>> GetCurrentRatesAsync(
            ExchangeId exchange, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class UnusedRepository : IHistoricalRatesRepository
    {
        public Task<IReadOnlyList<HistoricalFundingRate>> GetPaymentsAsync(
            DateTimeOffset since, DateTimeOffset until, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<HistoricalFundingRate>> GetHistoryAsync(
            HistoricalRatesQuery query, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<DateTimeOffset?> GetLastFundingTimeAsync(
            ExchangeId exchange, Symbol symbol, CancellationToken cancellationToken) =>
            Task.FromResult<DateTimeOffset?>(null);

        public Task StoreHistoryAsync(
            IReadOnlyCollection<HistoricalFundingRate> rates, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class RecordingPublisher : IMessagePublisher
    {
        public MessagePublishResult Result { get; init; } = MessagePublishResult.Success;
        public List<SentMessage> Messages { get; } = [];

        public Task<MessagePublishResult> PublishAsync<T>(
            string exchange,
            string routingKey,
            MessageEnvelope<T> message,
            IReadOnlyDictionary<string, object?>? headers,
            CancellationToken cancellationToken)
        {
            Messages.Add(new SentMessage(
                routingKey, message.MessageId, message.OccurredOnUtc, message.Payload!,
                headers ?? new Dictionary<string, object?>()));
            return Task.FromResult(Result);
        }
    }

    private sealed record SentMessage(
        string RoutingKey,
        Guid MessageId,
        DateTimeOffset OccurredOnUtc,
        object Payload,
        IReadOnlyDictionary<string, object?> Headers);
}
