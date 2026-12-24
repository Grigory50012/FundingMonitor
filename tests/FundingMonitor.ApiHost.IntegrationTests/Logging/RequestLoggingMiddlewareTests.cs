using FundingMonitor.ApiHost.Shared.Middleware;
using FundingMonitor.SharedKernel;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FundingMonitor.ApiHost.IntegrationTests.Logging;

public sealed class RequestLoggingMiddlewareTests
{
    [Theory]
    [InlineData(200)]
    [InlineData(400)]
    [InlineData(404)]
    [InlineData(500)]
    public async Task Logs_final_status_once(int status)
    {
        var context = new DefaultHttpContext { TraceIdentifier = "request-test" };
        context.Request.Path = "/test";
        context.Request.QueryString = new QueryString("?secret=hidden");
        context.Response.Body = new MemoryStream();
        var logger = new RecordingLogger<RequestLoggingMiddleware>();
        var exceptionLogger = new RecordingLogger<ExceptionHandlingMiddleware>();
        var handler = new ExceptionHandlingMiddleware(httpContext =>
        {
            if (status == 500)
                throw new InvalidOperationException();
            httpContext.Response.StatusCode = status;
            return Task.CompletedTask;
        }, exceptionLogger);
        await new RequestLoggingMiddleware(handler.InvokeAsync, logger).InvokeAsync(context);
        Assert.Empty(exceptionLogger.Events);
        Assert.Equal(status == 500, Assert.Single(logger.Exceptions) is not null);
        var entry = Assert.Single(logger.Events).ToDictionary(p => p.Key, p => p.Value);
        Assert.Equal(status, entry["StatusCode"]);
        Assert.Equal("/test", entry["Path"]);
        Assert.True((double)entry["DurationMs"]! >= 0);
    }

    [Theory]
    [InlineData(false, LogLevel.Warning)]
    [InlineData(true, LogLevel.Information)]
    public async Task Expected_client_error_is_logged_as_information(bool expected, LogLevel level)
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
