using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using In.DataAccess.Entity.Abstract;
using In.DataAccess.Repository.Abstract;
using MongoDB.Bson;
using MongoDB.Driver;
using MongoDB.Driver.Linq;

namespace In.DataAccess.Mongo;

public class MongoDatasetUow(IMongoCtx ctx) : IDataSetUow
{
    private readonly IMongoDatabase database = ctx.Db;
    private readonly List<PendingWrite> writes = new();

    public IQueryable<T> GetQuery<T>() where T : class, IHasKey => database.Collection<T>().AsQueryable();

    public async Task<ICollection<T>> Find<T>(Expression<Func<T, bool>> expression, CancellationToken cancellationToken = default) where T : class =>
        await database.Collection<T>().Find(expression).ToListAsync(cancellationToken);

    public Task<T> FindOne<T>(Expression<Func<T, bool>> expression, CancellationToken cancellationToken = default) where T : class =>
        database.Collection<T>().Find(expression).FirstOrDefaultAsync(cancellationToken);

    public async Task<T[]> GetAll<T>(CancellationToken cancellationToken = default) where T : class =>
        (await database.Collection<T>().AsQueryable().ToListAsync(cancellationToken)).ToArray();

    public void AddEntity<T>(T entity) where T : class => AddRange(new[] { entity });

    public void AddRange<T>(IEnumerable<T> entities) where T : class =>
        Stage<T>(entities.Select(entity => new InsertOneModel<T>(entity)));

    public void Update<T>(T entity) where T : class =>
        Stage<T>(new[] { new ReplaceOneModel<T>(ById(entity), entity) });

    public void RemoveEntity<T>(T entity) where T : class => RemoveRange(new[] { entity });

    public void RemoveRange<T>(IEnumerable<T> entities) where T : class =>
        Stage<T>(entities.Select(entity => new DeleteOneModel<T>(ById(entity))));

    private static FilterDefinition<T> ById<T>(T entity) where T : class
    {
        var document = entity.ToBsonDocument(typeof(T));
        if (!document.TryGetValue("_id", out var id) || id.IsBsonNull)
            throw new InvalidOperationException($"Entity {typeof(T).Name} has no MongoDB identifier");
        return new BsonDocumentFilterDefinition<T>(new BsonDocument("_id", id));
    }

    private void Stage<T>(IEnumerable<WriteModel<T>> models) where T : class
    {
        var batch = models.ToArray();
        if (batch.Length == 0) return;
        var collection = database.Collection<T>();
        writes.Add(new PendingWrite(
            session => Count(collection.BulkWrite(session, batch)),
            async (session, token) => Count(await collection.BulkWriteAsync(session, batch, cancellationToken: token))));
    }

    private static int Count<T>(BulkWriteResult<T> result) =>
        checked((int)(result.InsertedCount + result.ModifiedCount + result.DeletedCount));

    public async Task<int> CommitAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (writes.Count == 0) return 0;
        using var session = await database.Client.StartSessionAsync(cancellationToken: cancellationToken);
        var count = await session.WithTransactionAsync(async (transaction, token) =>
        {
            var total = 0;
            foreach (var write in writes) total += await write.ExecuteAsync(transaction, token);
            return total;
        }, cancellationToken: cancellationToken);
        writes.Clear();
        return count;
    }

    public int Commit()
    {
        if (writes.Count == 0) return 0;
        using var session = database.Client.StartSession();
        var count = session.WithTransaction((transaction, _) =>
        {
            var total = 0;
            foreach (var write in writes) total += write.Execute(transaction);
            return total;
        });
        writes.Clear();
        return count;
    }

    private sealed record PendingWrite(Func<IClientSessionHandle, int> Execute,
        Func<IClientSessionHandle, CancellationToken, Task<int>> ExecuteAsync);
}
