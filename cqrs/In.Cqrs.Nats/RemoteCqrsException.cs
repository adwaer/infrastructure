namespace In.Cqrs.Nats;

public sealed class RemoteCqrsException(string subject, string code)
    : Exception($"Remote CQRS request to '{subject}' failed: {code}")
{
    public string Subject { get; } = subject;
    public string Code { get; } = code;
}
