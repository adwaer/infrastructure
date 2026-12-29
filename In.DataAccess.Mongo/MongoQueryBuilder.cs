using System;
using In.DataAccess.Entity.Abstract;
using In.DataAccess.Queries;
using Microsoft.Extensions.DependencyInjection;

namespace In.DataAccess.Mongo
{
    public sealed class MongoQueryBuilder(IServiceProvider services) : IQueryBuilder
    {
        public IGenericQueryBuilder<TEntity> ForGeneric<TEntity>() where TEntity : class, IHasKey
        {
            return services.GetRequiredService<IGenericQueryBuilder<TEntity>>();
        }
    }
}
