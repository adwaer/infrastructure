using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Threading.Tasks;
using X.PagedList;

namespace In.DataAccess.Queries
{
    public interface IGenericQuery<T>
    {
        Task<T> FirstOrDefaultAsync();

        Task<IEnumerable<T>> AllAsync();

        Task<IPagedList<T>> PagedAsync(int pageNumber, int pageSize);

        Task<int> CountAsync();

        Task<T> MinAsync();

        Task<T> MaxAsync();

        Task<decimal> SumAsync(Expression<Func<T, decimal>> expression);

        Task<decimal> AverageAsync(Expression<Func<T, decimal>> expression);
    }
}
