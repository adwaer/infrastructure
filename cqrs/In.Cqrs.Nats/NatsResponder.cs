using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NATS.Client.Core;

namespace In.Cqrs.Nats;

internal sealed class NatsResponder(
    NatsConnection connection,
    NatsCqrsOptions options,
    RequestRegistry registry,
    IServiceScopeFactory scopes,
    TimeProvider time,
    ILogger<NatsResponder> logger) : BackgroundService
{
    private readonly SemaphoreSlim handlerSlots = new(options.MaxConcurrentHandlers, options.MaxConcurrentHandlers);
    private readonly HashSet<string> handlerSubjects = registry.Handlers.Select(handler => handler.Subject).ToHashSet(StringComparer.Ordinal);
    private readonly List<(RequestRegistration Registration, INatsSub<byte[]> Subscription)> subscriptions = [];

    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        if (registry.Handlers.Count == 0)
            throw new InvalidOperationException("No CQRS handlers registered for the NATS responder");
        connection.MessageDropped += OnMessageDroppedAsync;
        try
        {
            foreach (var registration in registry.Handlers)
            {
                var subscription = await connection.SubscribeCoreAsync<byte[]>(registration.Subject, options.QueueGroup,
                    opts: new NatsSubOpts
                    {
                        ChannelOpts = new NatsSubChannelOpts
                        {
                            Capacity = options.PendingMessagesPerSubject,
                            FullMode = BoundedChannelFullMode.DropWrite
                        }
                    }, cancellationToken: cancellationToken).ConfigureAwait(false);
                subscriptions.Add((registration, subscription));
            }
            await connection.PingAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
            await base.StartAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            connection.MessageDropped -= OnMessageDroppedAsync;
            await DisposeSubscriptions().ConfigureAwait(false);
            throw;
        }
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.WhenAll(subscriptions.Select(item => ProcessAsync(item.Registration, item.Subscription, stoppingToken)));

    private Task ProcessAsync(RequestRegistration registration, INatsSub<byte[]> subscription, CancellationToken stoppingToken) =>
        Parallel.ForEachAsync(subscription.Msgs.ReadAllAsync(stoppingToken),
            new ParallelOptions { MaxDegreeOfParallelism = options.MaxConcurrencyPerSubject, CancellationToken = stoppingToken },
            (message, ct) => RespondAsync(registration, message, ct));

    private async ValueTask RespondAsync(RequestRegistration registration, NatsMsg<byte[]> message, CancellationToken stoppingToken)
    {
        if (string.IsNullOrEmpty(message.ReplyTo)) return;

        WireReply reply;
        if (!await handlerSlots.WaitAsync(0, stoppingToken).ConfigureAwait(false))
        {
            await ReplyAsync(message.ReplyTo, registration.Subject, WireReply.Failure("overloaded"), stoppingToken).ConfigureAwait(false);
            return;
        }
        try
        {
            message.EnsureSuccess();
            WireRequest? request;
            try
            {
                request = message.Data is null ? null : JsonSerializer.Deserialize<WireRequest>(message.Data);
            }
            catch (JsonException)
            {
                request = null;
            }

            reply = request is null
                ? WireReply.Failure("invalid_request")
                : await ExecuteAsync(registration, request, stoppingToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            return;
        }
        catch (Exception ex)
        {
            logger.LogError("CQRS handler failed for {Subject} ({ExceptionType})", registration.Subject, ex.GetType().Name);
            reply = WireReply.Failure("handler_failed");
        }

        finally { handlerSlots.Release(); }

        await ReplyAsync(message.ReplyTo, registration.Subject, reply, stoppingToken).ConfigureAwait(false);
    }

    private async ValueTask OnMessageDroppedAsync(object? sender, NatsMessageDroppedEventArgs args)
    {
        // NATS dispatches this event off the socket reader. Replying with an explicit rejection
        // keeps the incoming subscription non-blocking, including during nested calls.
        if (string.IsNullOrEmpty(args.ReplyTo) || !handlerSubjects.Contains(args.Subject))
            return;
        using var deadline = new CancellationTokenSource(options.RequestTimeout);
        await ReplyAsync(args.ReplyTo, args.Subject, WireReply.Failure("overloaded"), deadline.Token).ConfigureAwait(false);
    }

    private async ValueTask ReplyAsync(string replyTo, string subject, WireReply reply, CancellationToken cancellationToken)
    {
        try
        {
            await connection.PublishAsync(replyTo, JsonSerializer.SerializeToUtf8Bytes(reply),
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (NatsPayloadTooLargeException)
        {
            try
            {
                await connection.PublishAsync(replyTo, JsonSerializer.SerializeToUtf8Bytes(WireReply.Failure("response_too_large")),
                    cancellationToken: cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
            catch (NatsException ex) { logger.LogWarning(ex, "CQRS rejection could not be sent for {Subject}", subject); }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (NatsException ex) { logger.LogWarning(ex, "CQRS reply could not be sent for {Subject}", subject); }
    }

    private async Task<WireReply> ExecuteAsync(RequestRegistration registration, WireRequest request, CancellationToken stoppingToken)
    {
        var remaining = request.Deadline - time.GetUtcNow();
        if (remaining <= TimeSpan.Zero) return WireReply.Failure("deadline_exceeded");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        deadline.CancelAfter(remaining < options.RequestTimeout ? remaining : options.RequestTimeout);

        object? value;
        try
        {
            value = request.Payload.ValueKind == JsonValueKind.Undefined ? null : request.Payload.Deserialize(registration.RequestType);
        }
        catch (JsonException)
        {
            return WireReply.Failure("invalid_request");
        }
        if (value is null) return WireReply.Failure("invalid_request");

        await using var scope = scopes.CreateAsyncScope();
        try
        {
            var result = await registration.ExecuteAsync(scope.ServiceProvider, value, deadline.Token).ConfigureAwait(false);
            deadline.Token.ThrowIfCancellationRequested();
            return new WireReply(true, JsonSerializer.SerializeToElement(result, registration.ResponseType), null);
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested && !stoppingToken.IsCancellationRequested)
        {
            return WireReply.Failure("deadline_exceeded");
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        try { await base.StopAsync(cancellationToken).ConfigureAwait(false); }
        finally
        {
            connection.MessageDropped -= OnMessageDroppedAsync;
            await DisposeSubscriptions().ConfigureAwait(false);
        }
    }

    private async Task DisposeSubscriptions()
    {
        foreach (var item in subscriptions)
            await item.Subscription.DisposeAsync().ConfigureAwait(false);
        subscriptions.Clear();
    }
}
