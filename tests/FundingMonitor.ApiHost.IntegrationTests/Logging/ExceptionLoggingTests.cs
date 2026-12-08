using FundingMonitor.ApiHost.Shared.Middleware;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Xunit;

namespace FundingMonitor.ApiHost.IntegrationTests.Logging;

public sealed class ExceptionLoggingTests
{
    [Fact]
    public async Task Unexpected_cancellation_remains_an_error()
    {
        var logger = new RecordingLogger<ExceptionHandlingMiddleware>();
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        await new ExceptionHandlingMiddleware(_ => throw new OperationCanceledException(), logger).InvokeAsync(context);
        Assert.Contains(LogLevel.Error, logger.Levels);
        Assert.False(context.Items.ContainsKey(RequestLoggingMiddleware.CancelledKey));
    }

    [Fact]
    public async Task Exception_after_the_response_started_is_rethrown()
    {
        var logger = new RecordingLogger<ExceptionHandlingMiddleware>();
        var context = new DefaultHttpContext();
        context.Features.Set<Microsoft.AspNetCore.Http.Features.IHttpResponseFeature>(new StartedResponseFeature());
        var middleware = new ExceptionHandlingMiddleware(_ => throw new InvalidOperationException("Failed mid-stream"), logger);

        await Assert.ThrowsAsync<InvalidOperationException>(() => middleware.InvokeAsync(context));
        Assert.Empty(logger.Levels);
    }

    [Fact]
    public async Task Request_aborted_by_the_client_is_not_an_error()
    {
        var logger = new RecordingLogger<ExceptionHandlingMiddleware>();
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        context.RequestAborted = new CancellationToken(true);
        var middleware = new ExceptionHandlingMiddleware(_ => throw new OperationCanceledException(), logger);
        await middleware.InvokeAsync(context);
        Assert.DoesNotContain(logger.Levels, level => level >= LogLevel.Error);
        Assert.Equal(503, context.Response.StatusCode);
    }

    [Fact]
    public async Task Unexpected_exception_returns_problem_details_without_internals()
    {
        var logger = new RecordingLogger<ExceptionHandlingMiddleware>();
        var context = new DefaultHttpContext { TraceIdentifier = "trace-1" };
        context.Response.Body = new MemoryStream();
        var middleware = new ExceptionHandlingMiddleware(_ => throw new InvalidOperationException("secret detail"), logger);

        await middleware.InvokeAsync(context);

        Assert.Equal(500, context.Response.StatusCode);
        Assert.Equal("application/problem+json", context.Response.ContentType);
        context.Response.Body.Position = 0;
        using var body = await System.Text.Json.JsonDocument.ParseAsync(context.Response.Body,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(500, body.RootElement.GetProperty("status").GetInt32());
        Assert.Equal("trace-1", body.RootElement.GetProperty("traceId").GetString());
        Assert.DoesNotContain("secret detail", body.RootElement.GetRawText());
        Assert.Contains(LogLevel.Error, logger.Levels);
    }
}

internal sealed class StartedResponseFeature : Microsoft.AspNetCore.Http.Features.HttpResponseFeature
{
    public override bool HasStarted => true;
}

internal sealed class RecordingLogger<T> : ILogger<T>
{
    public List<Exception?> Exceptions { get; } = [];
    public List<LogLevel> Levels { get; } = [];
    public List<IReadOnlyList<KeyValuePair<string, object?>>> Events { get; } = [];
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => true;
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        Levels.Add(logLevel);
        Exceptions.Add(exception);
        Events.Add(((IEnumerable<KeyValuePair<string, object?>>)state!).ToArray());
    }
}
