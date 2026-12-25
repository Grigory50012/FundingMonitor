using Microsoft.Extensions.Logging;

namespace FundingMonitor.ApiHost.IntegrationTests.Infrastructure;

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
