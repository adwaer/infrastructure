using Microsoft.Extensions.DependencyInjection;

namespace In.Cqrs.Nats.Queries;

/// <summary>Asynchronous single-flight catalog refresh shared across API request scopes.</summary>
internal sealed class DiscoveredQueryClientCatalog(GenericQueryDiscoveryOptions options, TimeProvider clock, IServiceScopeFactory scopes) : IQueryClientCatalog
{
    private readonly object refreshLock = new();
    private Task<CacheEntry>? refresh;
    private DateTimeOffset retryAfter;
    private CacheEntry? cached;

    // The worker's limit is validated against the snapshot before dispatch.
    public int MaxPageSize => int.MaxValue;
    public string EntityName(Type entity) => QueryTypeAlias.For(entity);
    public string ProjectionName(Type entity, Type result) => QueryTypeAlias.For(result);
    public void ValidateNavigation(Type entity, Type target, string path) { }

    public async Task<GenericQueryReply> ExecuteAsync(IRequestDispatcher dispatcher, GenericQueryRequest request, CancellationToken cancellationToken = default)
    {
        var previous = Volatile.Read(ref cached);
        var entry = await GetAsync(cancellationToken);
        try
        {
            entry.Validator.Validate(request);
        }
        catch (Exception error) when (ReferenceEquals(previous, entry) && error is InvalidOperationException or ArgumentOutOfRangeException)
        {
            // A newly exposed entity/member may be missing from the cached version.
            entry = await GetAsync(cancellationToken, entry);
            entry.Validator.Validate(request);
        }
        var reply = await dispatcher.AskAsync(request with { CatalogVersion = entry.Snapshot.Version }, cancellationToken);
        if (!reply.CatalogChanged) return reply;

        // A worker with a different catalog rejected the request before execution.
        entry = await GetAsync(cancellationToken, entry);
        entry.Validator.Validate(request);
        reply = await dispatcher.AskAsync(request with { CatalogVersion = entry.Snapshot.Version }, cancellationToken);
        if (reply.CatalogChanged) throw new InvalidOperationException("NATS generic query workers do not agree on the catalog version");
        return reply;
    }

    private Task<CacheEntry> GetAsync(CancellationToken cancellationToken, CacheEntry? rejected = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var entry = Volatile.Read(ref cached);
        if (IsCurrent(entry, rejected)) return Task.FromResult(entry!);

        TaskCompletionSource<CacheEntry>? pending = null;
        Task<CacheEntry> shared;
        lock (refreshLock)
        {
            entry = Volatile.Read(ref cached);
            if (IsCurrent(entry, rejected)) return Task.FromResult(entry!);
            if (refresh is null || (refresh.IsCompleted && retryAfter <= clock.GetUtcNow()))
            {
                pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
                refresh = pending.Task;
            }
            shared = refresh;
        }
        if (pending is not null) _ = RefreshAsync(pending);
        return shared.WaitAsync(cancellationToken);
    }

    private async Task RefreshAsync(TaskCompletionSource<CacheEntry> pending)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var dispatcher = scope.ServiceProvider.GetRequiredService<IRequestDispatcher>();
            var snapshot = await dispatcher.AskAsync(new GetQueryCatalog());
            var entry = new CacheEntry(snapshot, new CatalogQueryValidator(snapshot.Definition), clock.GetUtcNow() + options.CatalogCacheDuration);
            Volatile.Write(ref cached, entry);
            pending.TrySetResult(entry);
        }
        catch (Exception error)
        {
            lock (refreshLock) retryAfter = clock.GetUtcNow() + TimeSpan.FromSeconds(1);
            pending.TrySetException(error);
        }
    }

    private bool IsCurrent(CacheEntry? entry, CacheEntry? rejected) => entry is not null &&
        entry.ExpiresAt > clock.GetUtcNow() && !ReferenceEquals(entry, rejected);

    private sealed record CacheEntry(QueryCatalogSnapshot Snapshot, CatalogQueryValidator Validator, DateTimeOffset ExpiresAt);
}
