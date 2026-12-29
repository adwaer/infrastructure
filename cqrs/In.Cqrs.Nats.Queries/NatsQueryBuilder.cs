using In.DataAccess.Entity.Abstract;
using In.DataAccess.Queries;

namespace In.Cqrs.Nats.Queries;

internal sealed class NatsQueryBuilder(IRequestDispatcher dispatcher, IQueryClientCatalog catalog) : IQueryBuilder
{
    public IGenericQueryBuilder<TEntity> ForGeneric<TEntity>() where TEntity : class, IHasKey
    {
        return new RemoteEntityQuery<TEntity>(dispatcher, catalog,
            new GenericQueryRequest(catalog.EntityName(typeof(TEntity)), [], null, "first"));
    }
}

