namespace In.Cqrs.Nats.Queries;

internal sealed class QueryPlanExecutor(GenericQueryCatalog catalog)
{
    internal Task<GenericQueryReply> ExecuteAsync(IServiceProvider services, GenericQueryRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (request.Steps is null || request.Steps.Length > 64 ||
            request.Steps.Count(step => step is QueryFilter) > 32 || request.Steps.Count(step => step is QueryOrder) > 16)
            throw new InvalidOperationException("Invalid generic query shape");

        var source = catalog.Get(request.Entity);
        var builder = source.CreateBuilder(services);
        foreach (var step in request.Steps)
        {
            cancellationToken.ThrowIfCancellationRequested();
            switch (step)
            {
                case QueryFilter filter:
                    builder = source.ApplyFilter(builder, filter);
                    break;
                case QueryOrder order:
                    builder = source.ApplyOrder(builder, order);
                    break;
                case QueryNavigation navigation:
                    var target = catalog.Get(navigation.Target);
                    builder = catalog.Navigation(source, navigation.Path, target).Apply(builder);
                    source = target;
                    break;
                case QueryDerivedType derived:
                    var subtype = catalog.Get(derived.Target);
                    builder = source.ApplyDerivedType(builder, subtype);
                    source = subtype;
                    break;
                default:
                    throw new InvalidOperationException("Unsupported generic query operation");
            }
        }
        return source.ExecuteAsync(builder, request, cancellationToken);
    }
}
