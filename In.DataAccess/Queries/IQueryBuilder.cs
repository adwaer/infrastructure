using In.DataAccess.Entity.Abstract;

namespace In.DataAccess.Queries
{
    public interface IQueryBuilder
    {
        IGenericQueryBuilder<TEntity> ForGeneric<TEntity>() where TEntity : class, IHasKey;
    }
}
