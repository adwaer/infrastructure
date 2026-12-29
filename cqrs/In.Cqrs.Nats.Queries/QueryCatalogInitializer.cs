using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace In.Cqrs.Nats.Queries;

internal sealed class QueryCatalogInitializer(QueryCatalogSnapshot snapshot, ILogger<QueryCatalogInitializer> logger) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        logger.LogInformation("Discovered generic query catalog {Version} with {EntityCount} entities and {ProjectionCount} projections",
            snapshot.Version, snapshot.Definition.Entities.Length, snapshot.Definition.Entities.Sum(entity => entity.Projections.Length));
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
