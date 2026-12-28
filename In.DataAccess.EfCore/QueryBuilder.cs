using System;
using In.DataAccess.Entity.Abstract;
using In.DataAccess.Queries;
using Microsoft.Extensions.DependencyInjection;

namespace In.DataAccess.EfCore
{
    public sealed class QueryBuilder : IQueryBuilder
    {
        private readonly IServiceProvider _services;

        public QueryBuilder(IServiceProvider services)
        {
            _services = services;
        }

        public IGenericQueryBuilder<TEntity> ForGeneric<TEntity>() where TEntity : class, IHasKey
        {
            return _services.GetRequiredService<IGenericQueryBuilder<TEntity>>();
        }
    }
}
