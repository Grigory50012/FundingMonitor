using System.Diagnostics;
using FundingMonitor.SharedKernel;
using Microsoft.AspNetCore.Diagnostics;

namespace FundingMonitor.ApiHost.Shared.Middleware;

/// <summary>
/// Writes one record per request, with the exception if there was one: either the exception handler has turned it
/// into a response, or it comes through because the response had already started.
/// </summary>
public sealed class RequestLoggingMiddleware(
    RequestDelegate next,
    ILogger<RequestLoggingMiddleware> logger,
    IHostApplicationLifetime? lifetime = null)
{
    public async Task InvokeAsync(HttpContext context)
    {
        using var scope = logger.BeginScope(new Dictionary<string, object?>
        {
            ["RequestId"] = Activity.Current?.Id ?? context.TraceIdentifier
        });
        var started = Stopwatch.GetTimestamp();
        var completed = false;
        Exception? failure = null;
        try
        {
            await next(context);
            completed = true;
        }
        catch (Exception exception)
        {
            failure = exception;
            throw;
        }
        finally
        {
            failure ??= context.Features.Get<IExceptionHandlerFeature>()?.Error;
            var cancelled = context.RequestAborted.IsCancellationRequested ||
                failure is OperationCanceledException && lifetime?.ApplicationStopping.IsCancellationRequested == true;
            var level = cancelled ? LogLevel.Information
                : !completed || context.Response.StatusCode >= 500 ? LogLevel.Error
                : context.Response.StatusCode >= 400 && !context.Items.ContainsKey(RequestLogging.ExpectedClientErrorItem)
                    ? LogLevel.Warning
                    : LogLevel.Information;
            logger.Log(level, cancelled ? null : failure,
                "HTTP {Method} {Path} returned {StatusCode} in {DurationMs} ms; outcome {Outcome}",
                context.Request.Method, context.Request.Path.Value, context.Response.StatusCode,
                Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                cancelled ? "Cancelled" : completed ? "Completed" : "Aborted");
        }
    }
}
