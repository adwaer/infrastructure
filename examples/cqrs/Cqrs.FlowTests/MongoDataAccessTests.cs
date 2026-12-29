using System.Linq.Expressions;
using AutoMapper;
using In.DataAccess.Entity.Abstract;
using In.DataAccess.Mongo;
using In.DataAccess.Mongo.Config;
using In.DataAccess.Queries;
using In.DataAccess.Repository.Abstract;
using In.DataMapping.Automapper.Config;
using In.Specifications;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;
using Xunit;

namespace Cqrs.FlowTests;

public sealed class MongoDataAccessTests
{
    [MongoIntegrationFact]
    public async Task NativeMongoQueriesAndTransactionalWrites()
    {
        var url = Environment.GetEnvironmentVariable("CQRS_TEST_MONGO_URL");
        var client = new MongoClient(url);
        var databaseName = "cqrs_test_" + Guid.NewGuid().ToString("N");
        var database = client.GetDatabase(databaseName);
        try
        {
            var services = new ServiceCollection();
            services.AddSingleton<IMongoCtx>(new Context(database));
            services.AddMappingServices(typeof(MongoDataAccessTests).Assembly);
            services.AddMongoServices(typeof(MongoDataAccessTests).Assembly);
            await using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
            await using var scope = provider.CreateAsyncScope();
            var uow = scope.ServiceProvider.GetRequiredService<IDataSetUow>();
            Assert.Same(uow, scope.ServiceProvider.GetRequiredService<IDataSetUow>());
            var queries = scope.ServiceProvider.GetRequiredService<IQueryBuilder>();

            uow.AddRange(new[] { new Row { Id = 1, Amount = 10 }, new Row { Id = 2, Amount = 30 } });
            Assert.Equal(0, await queries.ForGeneric<Row>().CountAsync());
            Assert.Equal(2, await uow.CommitAsync());
            Assert.Equal(2, await queries.ForGeneric<Row>().CountAsync());
            Assert.Equal(40m, await queries.ForGeneric<Row>().SumAsync(row => row.Amount));
            Assert.Equal(20m, await queries.ForGeneric<Row>().AverageAsync(row => row.Amount));
            Assert.Equal(10m, await queries.ForGeneric<Row>().Select(row => row.Amount).MinAsync());
            Assert.Equal(30m, await queries.ForGeneric<Row>().Select(row => row.Amount).MaxAsync());
            var page = await queries.ForGeneric<Row>().OrderBy(row => row.Id).ProjectTo<RowDto>().PagedAsync(2, 1);
            Assert.Equal(2, page.TotalItemCount);
            Assert.Equal(30m, Assert.Single(page).Amount);
            Assert.Equal(1, await queries.ForGeneric<Row>().Where(new Predicate<Row>(row => row.Amount > 20)).CountAsync());

            var first = await uow.FindOne<Row>(row => row.Id == 1);
            first.Amount = 15;
            uow.Update(first);
            uow.RemoveEntity(new Row { Id = 2 });
            Assert.Equal(2, await uow.CommitAsync());
            Assert.Equal(15m, Assert.Single(await uow.GetAll<Row>()).Amount);

            await using var failedScope = provider.CreateAsyncScope();
            var failing = failedScope.ServiceProvider.GetRequiredService<IDataSetUow>();
            failing.AddEntity(new Row { Id = 3, Amount = 99 });
            failing.AddEntity(new Row { Id = 1, Amount = 99 });
            await Assert.ThrowsAnyAsync<MongoException>(() => failing.CommitAsync());
            Assert.Null(await uow.FindOne<Row>(row => row.Id == 3));
            Assert.Equal(1, await queries.ForGeneric<Row>().CountAsync());
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => queries.ForGeneric<Row>().CountAsync(cancelled.Token));
        }
        finally { await client.DropDatabaseAsync(databaseName); }
    }

    public sealed class Row : IHasKey<int>
    {
        public int Id { get; set; }
        public decimal Amount { get; set; }
    }
    public sealed class RowDto { public decimal Amount { get; set; } }
    public sealed class Mapping : Profile
    {
        public Mapping() => CreateMap<Row, RowDto>();
    }
    private sealed record Context(IMongoDatabase Db) : IMongoCtx;
    private sealed class Predicate<T>(Expression<Func<T, bool>> expression) : Specification<T>
    {
        public override Expression<Func<T, bool>> ToExpression() => expression;
    }
}

internal sealed class MongoIntegrationFactAttribute : FactAttribute
{
    public MongoIntegrationFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CQRS_TEST_MONGO_URL")))
            Skip = "CQRS_TEST_MONGO_URL must point to a MongoDB replica set";
    }
}
