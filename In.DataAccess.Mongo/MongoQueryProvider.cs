using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using In.DataAccess.Entity.Abstract;
using In.DataAccess.Repository.Abstract;
using MongoDB.Driver;
using MongoDB.Driver.Linq;

namespace In.DataAccess.Mongo
{
    public class MongoQueryProvider : ISimpleQueryProvider, IGreedyQueryProvider
    {
        private readonly IMongoDatabase _database;

        public MongoQueryProvider(IMongoCtx ctx)
        {
            _database = ctx.Db;
        }

        public IQueryable<TEntity> GetQuery<TEntity>() where TEntity : class
        {
            return _database.Collection<TEntity>()
                .AsQueryable();
        }

        public async Task<ICollection<T>> Get<T>(IQueryable<T> queryable, CancellationToken cancellationToken = default)
        {
            return await queryable.ToListAsync(cancellationToken);
        }

        public Task<T> GetOne<T>(IQueryable<T> queryable, CancellationToken cancellationToken = default)
        {
            return queryable.FirstOrDefaultAsync(cancellationToken);
        }
    }
}