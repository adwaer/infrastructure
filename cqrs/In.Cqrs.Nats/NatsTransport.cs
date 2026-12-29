using System.Text.Json;
using NATS.Client.Core;

namespace In.Cqrs.Nats;

internal sealed class NatsTransport(NatsConnection connection, NatsCqrsOptions options, TimeProvider time, NatsRequestAdmission admission) : IRequestTransport
{
    public async Task<object?> DispatchAsync(RequestRegistration registration, object request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(options.RequestTimeout);

        var expiresAt = time.GetUtcNow() + options.RequestTimeout;
        NatsMsg<byte[]> response;
        SemaphoreSlim? permit = null;
        try
        {
            permit = await admission.EnterAsync(registration.Subject, deadline.Token).ConfigureAwait(false);
            var envelope = new WireRequest(JsonSerializer.SerializeToElement(request, registration.RequestType), expiresAt);
            response = await connection.RequestAsync<byte[], byte[]>(registration.Subject,
                JsonSerializer.SerializeToUtf8Bytes(envelope),
                replyOpts: new NatsSubOpts { Timeout = options.RequestTimeout, ThrowIfNoResponders = true },
                cancellationToken: deadline.Token).ConfigureAwait(false);
            response.EnsureSuccess();
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"CQRS request to '{registration.Subject}' timed out");
        }
        catch (NatsNoReplyException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new TimeoutException($"CQRS request to '{registration.Subject}' timed out");
        }
        catch (NatsTimeoutException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new TimeoutException($"CQRS request to '{registration.Subject}' timed out");
        }
        finally { permit?.Release(); }
        cancellationToken.ThrowIfCancellationRequested();
        if (deadline.IsCancellationRequested) throw new TimeoutException($"CQRS request to '{registration.Subject}' timed out");

        WireReply? reply;
        try
        {
            reply = response.Data is null ? null : JsonSerializer.Deserialize<WireReply>(response.Data);
        }
        catch (JsonException)
        {
            throw new RemoteCqrsException(registration.Subject, "invalid_reply");
        }
        if (reply is null || (reply.Success && reply.ErrorCode is not null))
            throw new RemoteCqrsException(registration.Subject, "invalid_reply");
        if (!reply.Success)
        {
            if (reply.ErrorCode == "deadline_exceeded")
                throw new TimeoutException($"CQRS request to '{registration.Subject}' timed out");
            throw new RemoteCqrsException(registration.Subject, reply.ErrorCode ?? "invalid_reply");
        }

        // A JSON null is a legitimate result for nullable/reference response contracts.
        if (reply.Payload is null)
        {
            if (registration.ResponseType.IsValueType && Nullable.GetUnderlyingType(registration.ResponseType) is null)
                throw new RemoteCqrsException(registration.Subject, "invalid_reply");
            return null;
        }
        try
        {
            return reply.Payload.Value.Deserialize(registration.ResponseType);
        }
        catch (JsonException)
        {
            throw new RemoteCqrsException(registration.Subject, "invalid_reply");
        }
    }
}
