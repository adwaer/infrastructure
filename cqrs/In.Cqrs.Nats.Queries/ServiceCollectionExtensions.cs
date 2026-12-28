using In.DataAccess.Queries;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace In.Cqrs.Nats.Queries;

public static class ServiceCollectionExtensions
{
    /// <summary>Register the same catalog on the API and worker; enable respondents on the worker.</summary>
    public static IServiceCollection AddNatsGenericQueries(this IServiceCollection services,
        GenericQueryCatalog catalog, bool respond = false, bool useRemoteBuilder = true, string subject = "cqrs.generic-query.v1")
    {
        ArgumentNullException.ThrowIfNull(catalog);
        services.AddSingleton(catalog);
        if (useRemoteBuilder)
            services.Replace(ServiceDescriptor.Scoped<IQueryBuilder, NatsQueryBuilder>());
        return respond
            ? services.AddQuery<GenericQueryRequest, GenericQueryReply, GenericQueryHandler>(subject)
            : services.AddQuery<GenericQueryRequest, GenericQueryReply>(subject);
    }
}

internal sealed class GenericQueryHandler(GenericQueryCatalog catalog, IServiceProvider services)
    : IQueryHandler<GenericQueryRequest, GenericQueryReply>
{
    public Task<GenericQueryReply> HandleAsync(GenericQueryRequest request, CancellationToken cancellationToken) =>
        catalog.Get(request.Entity).ExecuteAsync(services, request, cancellationToken);
}
