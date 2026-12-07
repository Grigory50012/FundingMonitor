namespace FundingMonitor.CurrentMarketData.PublishPendingEvents;

internal sealed class OutboxOptions
{
    public const string SectionName = "CurrentMarketDataOutbox";

    public int PollIntervalSeconds { get; set; } = 2;
    public int BatchSize { get; set; } = 100;

    /// <summary>Days a published message is kept before the daily cleanup deletes it.</summary>
    public int RetentionDays { get; set; } = 7;
}
