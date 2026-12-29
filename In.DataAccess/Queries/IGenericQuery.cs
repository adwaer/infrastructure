using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using X.PagedList;

namespace In.DataAccess.Queries
{
    public interface IGenericQuery<T>
    {
        Task<T> FirstOrDefaultAsync(CancellationToken cancellationToken = default);

        Task<IEnumerable<T>> AllAsync(CancellationToken cancellationToken = default);

        Task<IPagedList<T>> PagedAsync(int pageNumber, int pageSize, CancellationToken cancellationToken = default);

        Task<int> CountAsync(CancellationToken cancellationToken = default);

        Task<T> MinAsync(CancellationToken cancellationToken = default);

        Task<T> MaxAsync(CancellationToken cancellationToken = default);

        Task<decimal> SumAsync(Expression<Func<T, decimal>> expression, CancellationToken cancellationToken = default);

        Task<decimal> AverageAsync(Expression<Func<T, decimal>> expression, CancellationToken cancellationToken = default);
    }
}
