using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using In.Specifications;

namespace In.DataAccess.Repository.Abstract
{
    public interface IRepository<TResult>
    {
        Task<IEnumerable<TResult>> Find(Specification<TResult> specification, CancellationToken cancellationToken = default);
        Task<TResult> FindOne(Specification<TResult> specification, CancellationToken cancellationToken = default);
        Task<TResult[]> GetAll(CancellationToken cancellationToken = default);
        
        void Add(TResult data);
        void Update(TResult entity);
        void Remove(TResult data);
        Task Save(CancellationToken cancellationToken = default);
    }
}
