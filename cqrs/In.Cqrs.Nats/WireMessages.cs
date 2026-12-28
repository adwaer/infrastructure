using System.Text.Json;

namespace In.Cqrs.Nats;

internal sealed record WireRequest(JsonElement Payload, DateTimeOffset Deadline);
internal sealed record WireReply(bool Success, JsonElement? Payload, string? ErrorCode)
{
    internal static WireReply Failure(string code) => new(false, null, code);
}
