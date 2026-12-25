using FundingMonitor.ApiHost.IntegrationTests.Infrastructure;
using Microsoft.Extensions.Logging;
using NLog.Extensions.Logging;
using System.Text.Json;
using NLog;
using NLog.Config;
using NLog.Targets;
using Xunit;

namespace FundingMonitor.ApiHost.IntegrationTests.Logging;

public sealed class NLogConfigurationTests
{
    [Theory]
    [InlineData("FundingMonitor.ApiHost/nlog.config")]
    [InlineData("FundingMonitor.DatabaseMigrator/nlog.migrator.config")]
    public void File_KeepsStructuredFieldsAndMultilineException(string configuration)
    {
        using var directory = new TemporaryDirectory();
        using var factory = new LogFactory();
        var config = new XmlLoggingConfiguration(RepositoryFiles.Source(configuration), factory);
        foreach (var target in config.AllTargets.OfType<FileTarget>())
            target.FileName = directory.File("app.jsonl");
        factory.Configuration = config;
        using var provider = new NLogLoggerProvider(new NLogProviderOptions { CaptureEventId = EventIdCaptureType.None }, factory);
        using var microsoftFactory = LoggerFactory.Create(builder => { builder.AddFilter<NLogLoggerProvider>(null, Microsoft.Extensions.Logging.LogLevel.Trace); builder.AddProvider(provider); });
        var logger = microsoftFactory.CreateLogger("FundingMonitor.Test");
        using (logger.BeginScope(new Dictionary<string, object?> { ["Exchange"] = "Binance", ["EventId"] = "business-event" }))
        {
            logger.LogWarning(new TimeoutException("Line one\nline two"), "Retry {Attempt}", 2);
            logger.LogDebug("Hidden detail");
        }
        factory.Flush(TimeSpan.FromSeconds(5));
        factory.Shutdown();
        using var record = JsonDocument.Parse(File.ReadAllLines(directory.File("app.jsonl")).Single());
        Assert.Equal("Binance", record.RootElement.GetProperty("Exchange").GetString());
        Assert.Equal("business-event", record.RootElement.GetProperty("EventId").GetString());
        Assert.Equal(2, record.RootElement.GetProperty("Attempt").GetInt32());
        Assert.Contains("TimeoutException", record.RootElement.GetProperty("Exception").GetString());
        Assert.EndsWith("Z", record.RootElement.GetProperty("Timestamp").GetString());
    }
}
