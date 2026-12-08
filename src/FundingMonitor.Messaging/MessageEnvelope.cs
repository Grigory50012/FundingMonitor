namespace FundingMonitor.Messaging;

public sealed record MessageEnvelope<T>(
    Guid MessageId,
    DateTimeOffset OccurredOnUtc,
    string MessageType,
    int Version,
    T Payload);
