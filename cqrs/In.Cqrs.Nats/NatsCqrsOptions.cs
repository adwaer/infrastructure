namespace In.Cqrs.Nats;

public sealed class NatsCqrsOptions
{
    public string Url { get; init; } = "nats://127.0.0.1:4222";
    public string QueueGroup { get; init; } = "cqrs";
    public TimeSpan RequestTimeout { get; init; } = TimeSpan.FromSeconds(30);
    public int MaxConcurrencyPerSubject { get; init; } = 16;
    public int PendingMessagesPerSubject { get; init; } = 256;
    public int MaxInFlightPerSubject { get; init; } = 256;
    public int MaxConcurrentHandlers { get; init; } = 256;

    internal void Validate()
    {
        if (string.IsNullOrWhiteSpace(Url) || string.IsNullOrWhiteSpace(QueueGroup) ||
            QueueGroup.Any(char.IsWhiteSpace) || RequestTimeout <= TimeSpan.Zero ||
            RequestTimeout > TimeSpan.FromDays(1) ||
            MaxConcurrencyPerSubject <= 0 || PendingMessagesPerSubject <= 0 ||
            MaxInFlightPerSubject <= 0 || MaxConcurrentHandlers <= 0)
            throw new ArgumentException("Invalid NATS CQRS configuration");
    }
}
