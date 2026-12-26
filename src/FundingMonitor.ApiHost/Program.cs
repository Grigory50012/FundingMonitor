using System.IO.Compression;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.ResponseCompression;
using FundingMonitor.ApiHost.Shared.Errors;
using FundingMonitor.ApiHost.Shared.Health;
using FundingMonitor.ApiHost.Shared.Middleware;
using FundingMonitor.Arbitrage;
using FundingMonitor.CoinIcons;
using FundingMonitor.CurrentMarketData;
using FundingMonitor.ExchangeIntegration;
using FundingMonitor.HistoricalRates;
using FundingMonitor.Positions;
using FundingMonitor.Hosting;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

using var logFactory = LocalLogging.Create(builder.Configuration, "api-host");
LocalLogging.Add(builder.Logging, logFactory);
try
{
    builder.Services.AddControllers().AddJsonOptions(options =>
        options.JsonSerializerOptions.NumberHandling = JsonNumberHandling.Strict);
    // The OpenAPI generator reads these options: without Strict, numbers are described as "number | string".
    builder.Services.ConfigureHttpJsonOptions(options =>
        options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict);
    builder.Services.AddOpenApi();
    builder.Services.AddProblemDetails();
    builder.Services.AddExceptionHandler<UnhandledExceptionHandler>();
    builder.Services.AddExchangeIntegrationModule();
    builder.Services.AddCurrentMarketDataModule(builder.Configuration);
    builder.Services.AddHistoricalRatesModule(builder.Configuration);
    builder.Services.AddArbitrageModule(builder.Configuration);
    builder.Services.AddPositionsModule(builder.Configuration);
    builder.Services.AddCoinIconsModule(builder.Configuration);
    // No CORS: the frontend reaches the API through its own origin (the Vite proxy). The API has no login, so an
    // allowed origin could read and delete the positions from any page open in the user's browser. AllowedHosts in
    // appsettings.json closes the way around it: a foreign domain pointed at this computer (DNS rebinding).
    // The arbitrage table polls about 1 MB of JSON every 5 seconds; Brotli or gzip cut it about 8 times.
    // Responses carry no secrets or cookies, so compressing over HTTPS does not expose anything (BREACH).
    builder.Services.AddResponseCompression(options => options.EnableForHttps = true);
    // The default level, Fastest, cuts the arbitrage JSON only about 3 times.
    builder.Services.Configure<BrotliCompressionProviderOptions>(options => options.Level = CompressionLevel.Optimal);
    builder.Services.Configure<GzipCompressionProviderOptions>(options => options.Level = CompressionLevel.Optimal);

    var app = builder.Build();
    app.UseResponseCompression();
    app.UseMiddleware<RequestLoggingMiddleware>();
    app.UseExceptionHandler();
    if (app.Environment.IsDevelopment())
    {
        app.MapOpenApi();
        app.MapScalarApiReference();
    }

    app.UseHttpsRedirection();
    app.MapControllers();
    app.MapHealthChecks("/health", new HealthCheckOptions { ResponseWriter = HealthResponseWriter.WriteAsync });

    app.Run();
}
catch (HostAbortedException)
{
    throw;
}
catch (Exception exception)
{
    logFactory.GetLogger("FundingMonitor.Hosting").Fatal(exception, "Application terminated unexpectedly");
    throw;
}
finally
{
    logFactory.Flush(TimeSpan.FromSeconds(5));
}

public partial class Program;
