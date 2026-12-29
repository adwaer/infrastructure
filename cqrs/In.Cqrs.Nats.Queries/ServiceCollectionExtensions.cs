using System.Text.Json;
using In.DataAccess.Metadata;
using In.DataAccess.Queries;
using In.DataMapping.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace In.Cqrs.Nats.Queries;

public static class ServiceCollectionExtensions
{
    /// <summary>Register an explicitly configured catalog on both peers.</summary>
    public static IServiceCollection AddNatsGenericQueries(this IServiceCollection services,
        GenericQueryCatalog catalog, bool respond = false, bool useRemoteBuilder = true, string subject = "cqrs.generic-query.v2")
    {
        ArgumentNullException.ThrowIfNull(catalog);
        services.AddSingleton(catalog.Freeze());
        services.AddSingleton<IQueryClientCatalog>(new ManualQueryClientCatalog(catalog));
        return RegisterQueries(services, respond, useRemoteBuilder, subject);
    }

    /// <summary>Discover the worker catalog from the registered data access and mapping metadata providers.</summary>
    public static IServiceCollection AddNatsGenericQueries(this IServiceCollection services,
        Action<GenericQueryDiscoveryOptions>? configure = null, bool respond = false, bool useRemoteBuilder = true,
        string subject = "cqrs.generic-query.v2")
    {
        var options = new GenericQueryDiscoveryOptions();
        configure?.Invoke(options);
        options.Validate();
        if (respond)
        {
            services.AddSingleton(provider =>
            {
                using var scope = provider.CreateScope();
                return AutomaticQueryCatalogBuilder.Build(scope.ServiceProvider.GetRequiredService<IEntityMetadataProvider>(),
                    scope.ServiceProvider.GetServices<IProjectionMetadataProvider>(), options).Freeze();
            });
            services.AddQuery<GetQueryCatalog, QueryCatalogSnapshot, GetQueryCatalogHandler>(subject + ".catalog");
            services.AddHostedService<QueryCatalogInitializer>();
        }
        else services.AddQuery<GetQueryCatalog, QueryCatalogSnapshot>(subject + ".catalog");
        if (useRemoteBuilder)
        {
            services.TryAddSingleton(TimeProvider.System);
            services.AddSingleton<IQueryClientCatalog>(provider =>
                new DiscoveredQueryClientCatalog(options, provider.GetRequiredService<TimeProvider>(), provider.GetRequiredService<IServiceScopeFactory>()));
        }
        return RegisterQueries(services, respond, useRemoteBuilder, subject);
    }

    private static IServiceCollection RegisterQueries(IServiceCollection services, bool respond, bool useRemoteBuilder, string subject)
    {
        if (useRemoteBuilder) services.Replace(ServiceDescriptor.Scoped<IQueryBuilder, NatsQueryBuilder>());
        if (!respond) return services.AddQuery<GenericQueryRequest, GenericQueryReply>(subject);
        services.TryAddSingleton<QueryPlanExecutor>();
        services.TryAddSingleton(provider => QueryCatalogSnapshot.Create(provider.GetRequiredService<GenericQueryCatalog>()));
        return services.AddQuery<GenericQueryRequest, GenericQueryReply, GenericQueryHandler>(subject);
    }
}

internal sealed class GenericQueryHandler(QueryPlanExecutor executor, QueryCatalogSnapshot snapshot, IServiceProvider services)
    : IQueryHandler<GenericQueryRequest, GenericQueryReply>
{
    public Task<GenericQueryReply> HandleAsync(GenericQueryRequest request, CancellationToken cancellationToken)
    {
        if (request.CatalogVersion is not null && request.CatalogVersion != snapshot.Version)
            return Task.FromResult(new GenericQueryReply(JsonSerializer.SerializeToElement<object?>(null), CatalogChanged: true));
        return executor.ExecuteAsync(services, request, cancellationToken);
    }
}
