using In.DataAccess.Entity.Abstract;
using In.DataAccess.Queries;

namespace In.Cqrs.Nats.Queries;

internal sealed class NatsQueryBuilder(IRequestDispatcher dispatcher, GenericQueryCatalog catalog) : IQueryBuilder
{
    public IGenericQueryBuilder<TEntity> ForGeneric<TEntity>() where TEntity : class, IHasKey =>
        new RemoteEntityQuery<TEntity>(dispatcher, catalog.Get(typeof(TEntity)));
}

