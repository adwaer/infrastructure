using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using In.DataAccess.Queries;
using Microsoft.EntityFrameworkCore;
using X.PagedList;

namespace In.DataAccess.EfCore
{
    public class GenericQuery<TSource> : IGenericQuery<TSource>
    {
        protected IQueryable<TSource> Queryable;

        internal GenericQuery(IQueryable<TSource> queryable)
        {
            Queryable = queryable;
        }

        public Task<TSource> FirstOrDefaultAsync(CancellationToken cancellationToken = default)
        {
            return Queryable.FirstOrDefaultAsync(cancellationToken);
        }

        public async Task<IEnumerable<TSource>> AllAsync(CancellationToken cancellationToken = default)
        {
            return await Queryable.ToArrayAsync(cancellationToken);
        }

        public async Task<IPagedList<TSource>> PagedAsync(int pageNumber, int pageSize, CancellationToken cancellationToken = default)
        {
            if (pageNumber < 1 || pageSize < 1 || (long)(pageNumber - 1) * pageSize > int.MaxValue)
                throw new ArgumentOutOfRangeException(nameof(pageSize), "Invalid page parameters");
            var total = await Queryable.CountAsync(cancellationToken);
            var items = await Queryable.Skip((pageNumber - 1) * pageSize).Take(pageSize).ToArrayAsync(cancellationToken);
            return new StaticPagedList<TSource>(items, pageNumber, pageSize, total);
        }

        public Task<int> CountAsync(CancellationToken cancellationToken = default) => Queryable.CountAsync(cancellationToken);

        public Task<TSource> MinAsync(CancellationToken cancellationToken = default) => Queryable.MinAsync(cancellationToken);

        public Task<TSource> MaxAsync(CancellationToken cancellationToken = default) => Queryable.MaxAsync(cancellationToken);

        public Task<decimal> AverageAsync(Expression<Func<TSource, decimal>> expression, CancellationToken cancellationToken = default) => Queryable.AverageAsync(expression, cancellationToken);

        public async Task<decimal> SumAsync(Expression<Func<TSource, decimal>> expression, CancellationToken cancellationToken = default)
        {
            return await Queryable.SumAsync(expression, cancellationToken);
        }
    }
}
