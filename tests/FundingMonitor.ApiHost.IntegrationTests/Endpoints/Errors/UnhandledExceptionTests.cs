using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using FundingMonitor.ApiHost.IntegrationTests.Infrastructure;
using FundingMonitor.CurrentMarketData.Contracts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace FundingMonitor.ApiHost.IntegrationTests.Endpoints.Errors;

/// <summary>An exception from an endpoint, through the whole pipeline of the host.</summary>
public sealed class UnhandledExceptionTests : IDisposable
{
    private const string Url = "/api/v1/Arbitrage/coins";
    private readonly OfflineApiFactory _host = new();
    private readonly WebApplicationFactory<Program> _factory;
    private readonly RecordingProvider _log = new();
    private readonly FailingMarket _market = new();

    public UnhandledExceptionTests() =>
        _factory = _host.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<ICurrentMarketDataModule>(_market);
            services.AddSingleton<ILoggerProvider>(_log);
        }));

    public void Dispose()
    {
        _factory.Dispose();
        _host.Dispose();
    }

    [Fact]
    public async Task Exception_IsA500WithoutInternalsAndIsLoggedOnce()
    {
        _market.Fail = _ => throw new InvalidOperationException("secret detail");
        using var client = CreateClient();

        using var response = await client.GetAsync(Url, TestContext.Current.CancellationToken);

        await AssertProblemAsync(response, HttpStatusCode.InternalServerError, "An error occurred while processing your request.");
        var entry = Assert.Single(_log.Entries, entry => entry.Level >= LogLevel.Warning);
        Assert.Equal((LogLevel.Error, "secret detail"), (entry.Level, entry.Exception?.Message));
    }

    [Fact]
    public async Task CancellationNobodyAskedFor_IsA503AndAnError()
    {
        _market.Fail = _ => throw new OperationCanceledException("inner timeout");
        using var client = CreateClient();

        using var response = await client.GetAsync(Url, TestContext.Current.CancellationToken);

        await AssertProblemAsync(response, HttpStatusCode.ServiceUnavailable, "The service is temporarily unavailable.");
        Assert.Equal(LogLevel.Error, Assert.Single(_log.Entries, entry => entry.Level >= LogLevel.Warning).Level);
    }

    [Fact]
    public async Task ClientThatDoesNotAcceptJson_StillGetsTheStatus()
    {
        _market.Fail = _ => throw new InvalidOperationException();
        using var client = CreateClient();
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("image/png"));

        using var response = await client.GetAsync(Url, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Single(_log.Entries, entry => entry.Level >= LogLevel.Warning);
    }

    [Fact]
    public async Task RequestAbortedByTheClient_IsNotAnError()
    {
        var started = new TaskCompletionSource();
        _market.Fail = async token =>
        {
            started.SetResult();
            await Task.Delay(Timeout.Infinite, token);
        };
        using var client = CreateClient();
        using var abort = new CancellationTokenSource();

        var request = client.GetAsync(Url, abort.Token);
        await started.Task;
        await abort.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request);

        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!_log.Entries.Any(entry => entry.Message.Contains("outcome Cancelled")) && DateTime.UtcNow < deadline)
            await Task.Delay(20, TestContext.Current.CancellationToken);
        var entry = Assert.Single(_log.Entries, entry => entry.Message.Contains("outcome Cancelled"));
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.DoesNotContain(_log.Entries, other => other.Level >= LogLevel.Warning);
    }

    /// <summary>Over HTTPS: a plain request adds a warning about the redirect to the log.</summary>
    private HttpClient CreateClient() =>
        _factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string title)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal(["status", "title", "traceId", "type"],
            body.RootElement.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal));
        Assert.Equal((int)status, body.RootElement.GetProperty("status").GetInt32());
        Assert.Equal(title, body.RootElement.GetProperty("title").GetString());
        Assert.NotEmpty(body.RootElement.GetProperty("traceId").GetString()!);
    }

    private sealed class FailingMarket : ICurrentMarketDataModule
    {
        public Func<CancellationToken, Task> Fail { get; set; } = _ => Task.CompletedTask;

        public async Task<IReadOnlyList<CurrentMarketDataView>> GetCurrentMarketDataAsync(CancellationToken cancellationToken)
        {
            await Fail(cancellationToken);
            return [];
        }
    }

    /// <summary>Everything any category logs, so that a second record of one failure is seen.</summary>
    private sealed class RecordingProvider : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<(LogLevel Level, string Message, Exception? Exception)> Entries { get; } = new();
        public ILogger CreateLogger(string categoryName) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Entries.Enqueue((logLevel, formatter(state, exception), exception));
        public void Dispose() { }
    }
}
