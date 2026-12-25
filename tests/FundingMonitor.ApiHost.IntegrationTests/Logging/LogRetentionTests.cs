using FundingMonitor.ApiHost.IntegrationTests.Infrastructure;
using NLog;
using NLog.Config;
using NLog.Targets;
using NLog.Targets.Wrappers;
using Xunit;

namespace FundingMonitor.ApiHost.IntegrationTests.Logging;

public sealed class LogRetentionTests
{
    [Fact]
    public void FileFailure_DoesNotReachTheCaller()
    {
        using var directory = new TemporaryDirectory();
        using var factory = new LogFactory();
        var config = new XmlLoggingConfiguration(RepositoryFiles.Source("FundingMonitor.ApiHost/nlog.config"), factory);
        // An existing directory cannot be opened as a log file.
        config.AllTargets.OfType<FileTarget>().Single().FileName = directory.Path;
        factory.Configuration = config;
        var error = Record.Exception(() =>
        {
            factory.GetLogger("FundingMonitor.Test").Error("Unavailable file");
            factory.Flush(TimeSpan.FromSeconds(5));
        });
        Assert.Null(error);
    }

    [Fact]
    public void Restart_AppendsAndDayRotationRemovesExpiredArchives()
    {
        using var directory = new TemporaryDirectory();
        void Write(string message)
        {
            using var factory = new LogFactory();
            var config = new XmlLoggingConfiguration(RepositoryFiles.Source("FundingMonitor.ApiHost/nlog.config"), factory);
            config.AllTargets.OfType<FileTarget>().Single().FileName = directory.File("app.jsonl");
            factory.Configuration = config;
            factory.GetLogger("FundingMonitor.Test").Info(message);
            factory.Flush(TimeSpan.FromSeconds(5));
        }
        Write("First run");
        Write("Second run");
        Assert.Equal(2, File.ReadAllLines(directory.File("app.jsonl")).Length);
        var old = DateTime.Now.AddDays(-10);
        var archive = directory.File("app_000.jsonl");
        File.WriteAllText(archive, "expired");
        File.SetLastWriteTime(archive, old);
        File.SetCreationTime(archive, old);
        File.SetLastWriteTime(directory.File("app.jsonl"), old);
        File.SetCreationTime(directory.File("app.jsonl"), old);
        Write("New day");
        Assert.False(File.Exists(archive), string.Join(",", Directory.GetFiles(directory.Path)));
        Assert.Contains("New day", File.ReadAllText(directory.File("app.jsonl")));
    }

    [Fact]
    public void Rotation_LimitsArchivesAndKeepsUnrelatedFiles()
    {
        using var directory = new TemporaryDirectory();
        using var factory = new LogFactory();
        var config = new XmlLoggingConfiguration(RepositoryFiles.Source("FundingMonitor.ApiHost/nlog.config"), factory);
        var file = config.AllTargets.OfType<FileTarget>().Single();
        Assert.Equal(20, file.MaxArchiveFiles);
        Assert.Equal(7, file.MaxArchiveDays);
        Assert.Equal(20971520, file.ArchiveAboveSize);
        Assert.Equal(FileArchivePeriod.Day, file.ArchiveEvery);
        var wrapper = config.AllTargets.OfType<AsyncTargetWrapper>().Single();
        Assert.Equal(10000, wrapper.QueueLimit);
        Assert.Equal(AsyncTargetWrapperOverflowAction.Discard, wrapper.OverflowAction);
        file.FileName = directory.File("app.jsonl");
        file.ArchiveAboveSize = 100;
        file.MaxArchiveFiles = 2;
        File.WriteAllText(directory.File("unrelated.jsonl"), "keep");
        factory.Configuration = config;
        var logger = factory.GetLogger("FundingMonitor.Test");
        for (var i = 0; i < 10; i++)
        {
            logger.Info("Record {Number}", i);
            factory.Flush(TimeSpan.FromSeconds(5));
        }
        factory.Shutdown();
        Assert.InRange(Directory.GetFiles(directory.Path, "app_*.jsonl").Length, 1, 2);
        Assert.Equal("keep", File.ReadAllText(directory.File("unrelated.jsonl")));
        Assert.Contains("Record 9", string.Join("\n", Directory.GetFiles(directory.Path, "app*.jsonl").Select(File.ReadAllText)));
    }
}
