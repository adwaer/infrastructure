using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using In.DataAccess.Entity.Abstract;
using In.DataAccess.Repository.Abstract;
using In.Specifications;

namespace In.DataAccess.Repository
{
    public class SimpleRepository<TEntity> : IRepository<TEntity> where TEntity : class, IHasKey
    {
        private readonly IDataSetUow _dataSetUow;

        public SimpleRepository(IDataSetUow dataSetUow)
        {
            _dataSetUow = dataSetUow;
        }

        public async Task<IEnumerable<TEntity>> Find(Specification<TEntity> specification, CancellationToken cancellationToken = default)
        {
            return await _dataSetUow.Find(specification.ToExpression(), cancellationToken);
        }

        public async Task<TEntity> FindOne(Specification<TEntity> specification, CancellationToken cancellationToken = default)
        {
            return await _dataSetUow
                .FindOne(specification.ToExpression(), cancellationToken);
        }

        public Task<TEntity[]> GetAll(CancellationToken cancellationToken = default)
        {
            return _dataSetUow.GetAll<TEntity>(cancellationToken);
        }

        public void Add(TEntity data)
        {
            _dataSetUow.AddEntity(data);
        }

        public void Update(TEntity entity)
        {
            _dataSetUow.Update(entity);
        }

        public void Remove(TEntity data)
        {
            _dataSetUow.RemoveEntity(data);
        }

        public async Task Save(CancellationToken cancellationToken = default)
        {
            await _dataSetUow.CommitAsync(cancellationToken);
        }

    }
}