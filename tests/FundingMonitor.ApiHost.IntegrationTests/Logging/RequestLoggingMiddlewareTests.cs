using FundingMonitor.ApiHost.IntegrationTests.Infrastructure;
using FundingMonitor.ApiHost.Shared.Middleware;
using FundingMonitor.SharedKernel;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Xunit;

namespace FundingMonitor.ApiHost.IntegrationTests.Logging;

public sealed class RequestLoggingMiddlewareTests
{
    [Theory]
    [InlineData(200, LogLevel.Information)]
    [InlineData(400, LogLevel.Warning)]
    [InlineData(500, LogLevel.Error)]
    public async Task Request_IsLoggedOnceWithItsFinalStatus(int status, LogLevel level)
    {
        var context = new DefaultHttpContext { TraceIdentifier = "request-test" };
        context.Request.Path = "/test";
        context.Request.QueryString = new QueryString("?secret=hidden");
        context.Response.Body = new MemoryStream();
        var logger = new RecordingLogger<RequestLoggingMiddleware>();
        await new RequestLoggingMiddleware(httpContext =>
        {
            // The exception handler leaves the exception it has answered here.
            if (status == 500)
                httpContext.Features.Set<IExceptionHandlerFeature>(new ExceptionHandlerFeature { Error = new InvalidOperationException() });
            httpContext.Response.StatusCode = status;
            return Task.CompletedTask;
        }, logger).InvokeAsync(context);
        Assert.Equal(status == 500, Assert.Single(logger.Exceptions) is not null);
        var entry = Assert.Single(logger.Events).ToDictionary(p => p.Key, p => p.Value);
        Assert.Equal(status, entry["StatusCode"]);
        Assert.Equal(level, Assert.Single(logger.Levels));
        Assert.Equal("/test", entry["Path"]);
        // The query string stays out of the log.
        Assert.DoesNotContain(entry.Values, value => value?.ToString()?.Contains("hidden", StringComparison.Ordinal) == true);
        Assert.True((double)entry["DurationMs"]! >= 0);
    }

    [Fact]
    public async Task ExceptionAfterTheResponseStarted_IsLoggedAndPassedOn()
    {
        var logger = new RecordingLogger<RequestLoggingMiddleware>();
        var middleware = new RequestLoggingMiddleware(_ => throw new InvalidOperationException("Failed mid-stream"), logger);

        await Assert.ThrowsAsync<InvalidOperationException>(() => middleware.InvokeAsync(new DefaultHttpContext()));

        Assert.Equal(LogLevel.Error, Assert.Single(logger.Levels));
        Assert.Equal("Failed mid-stream", Assert.Single(logger.Exceptions)?.Message);
    }

    [Theory]
    [InlineData(true, LogLevel.Information)]
    [InlineData(false, LogLevel.Error)]
    public async Task Cancellation_IsNotAnErrorOnlyWhileTheHostStops(bool stopping, LogLevel level)
    {
        var logger = new RecordingLogger<RequestLoggingMiddleware>();
        await new RequestLoggingMiddleware(httpContext =>
        {
            httpContext.Features.Set<IExceptionHandlerFeature>(new ExceptionHandlerFeature { Error = new OperationCanceledException() });
            httpContext.Response.StatusCode = 503;
            return Task.CompletedTask;
        }, logger, new Lifetime(stopping)).InvokeAsync(new DefaultHttpContext());
        Assert.Equal(level, Assert.Single(logger.Levels));
    }

    private sealed class Lifetime(bool stopping) : IHostApplicationLifetime
    {
        public CancellationToken ApplicationStarted => CancellationToken.None;
        public CancellationToken ApplicationStopping { get; } = new(stopping);
        public CancellationToken ApplicationStopped => CancellationToken.None;
        public void StopApplication() { }
    }

    [Theory]
    [InlineData(false, LogLevel.Warning)]
    [InlineData(true, LogLevel.Information)]
    public async Task ClientError_IsAWarningUnlessTheEndpointExpectsIt(bool expected, LogLevel level)
    {
        var context = new DefaultHttpContext { TraceIdentifier = "request-test" };
        context.Request.Path = "/api/v1/Coins/PFE/icon";
        var logger = new RecordingLogger<RequestLoggingMiddleware>();
        await new RequestLoggingMiddleware(httpContext =>
        {
            if (expected)
                httpContext.Items[RequestLogging.ExpectedClientErrorItem] = true;
            httpContext.Response.StatusCode = 404;
            return Task.CompletedTask;
        }, logger).InvokeAsync(context);
        Assert.Equal(level, Assert.Single(logger.Levels));
    }
}
