using System.Linq.Expressions;
using Cqrs.Domain.Features.Ordering.Models;
using Cqrs.Domain.Features.Ordering.QueryResult;
using Cqrs.Domain.Models;
using Ef.Dal;
using In.Cqrs.Nats;
using In.Cqrs.Nats.Queries;
using In.DataAccess.EfCore.Config;
using In.DataAccess.Queries;
using In.DataMapping.Automapper.Config;
using In.Specifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace Cqrs.FlowTests;

public sealed class NatsGenericQueryTests
{
    [Fact]
    [Trait("Category", "Integration")]
    public async Task RegisteredEntitiesAndProjectionsWorkThroughOneRemoteBuilder()
    {
        var catalog = new GenericQueryCatalog()
            .AddEntity<UserBalance>("balance", true, nameof(UserBalance.UserId), nameof(UserBalance.Balance))
            .AddProjection<UserBalance, BalanceItem>("item")
            .AddProjection<UserBalance, MutableBalance>("mutable-item")
            .AddEntity<SimpleMessageResult>("audit", false, nameof(SimpleMessageResult.Body), nameof(SimpleMessageResult.Id));
        var subject = $"cqrs.generic-query.test.{Guid.NewGuid():N}";
        var url = Environment.GetEnvironmentVariable("NATS_TEST_URL") ?? "nats://127.0.0.1:4222";
        var options = new NatsCqrsOptions { Url = url, QueueGroup = "query-catalog-test" };
        var workerBuilder = Host.CreateApplicationBuilder();
        // Keep a fixed database name across worker scopes.
        var database = Guid.NewGuid().ToString();
        workerBuilder.Services.AddDbContext<EfCtx>(db => db.UseInMemoryDatabase(database));
        workerBuilder.Services.AddEfCoreServices<EfCtx>(typeof(EfCtx).Assembly);
        workerBuilder.Services.AddMappingServices();
        workerBuilder.Services.AddNatsCqrs(options).AddNatsCqrsResponders()
            .AddNatsGenericQueries(catalog, respond: true, useRemoteBuilder: false, subject: subject);
        using var worker = workerBuilder.Build();
        await using (var seed = worker.Services.CreateAsyncScope())
        {
            var db = seed.ServiceProvider.GetRequiredService<EfCtx>();
            db.UserBalances.AddRange(new UserBalance { UserId = 1, Balance = 100 },
                new UserBalance { UserId = 2, Balance = 7 }, new UserBalance { UserId = 3, Balance = 100 });
            db.SimpleMessageResults.AddRange(new SimpleMessageResult { Body = "sent" }, new SimpleMessageResult { Body = null });
            await db.SaveChangesAsync();
        }
        await worker.StartAsync();
        try
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddNatsCqrs(options).AddNatsGenericQueries(catalog, subject: subject);
            await using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
            await using var scope = provider.CreateAsyncScope();
            var queries = scope.ServiceProvider.GetRequiredService<IQueryBuilder>();
            var minimum = 10m;
            var filtered = queries.ForGeneric<UserBalance>().Where(new Predicate<UserBalance>(x => x.Balance >= minimum && x.UserId != 4));
            var page = await filtered.OrderBy(x => x.Balance, descending: true).ThenBy(x => x.UserId, descending: true)
                .Select(x => new BalanceItem(x.UserId, x.Balance)).PagedAsync(1, 1);
            Assert.Equal(2, page.TotalItemCount);
            Assert.Equal(new BalanceItem(3, 100), Assert.Single(page));
            Assert.Equal(3, await queries.ForGeneric<UserBalance>().CountAsync());
            var ids = new[] { 1, 3 };
            Assert.Equal(2, await queries.ForGeneric<UserBalance>().Where(new Predicate<UserBalance>(x => ids.Contains(x.UserId))).CountAsync());
            Assert.Equal(1, await queries.ForGeneric<UserBalance>().Where(new Predicate<UserBalance>(x => new[] { 2, 99 }.Contains(x.UserId))).CountAsync());
            Assert.Equal(2, await filtered.CountAsync());
            Assert.Equal(207m, await queries.ForGeneric<UserBalance>().SumAsync(x => x.Balance));
            var amounts = queries.ForGeneric<UserBalance>().Select(x => x.Balance);
            Assert.Equal(7m, await amounts.MinAsync());
            Assert.Equal(100m, await amounts.MaxAsync());
            Assert.Equal(207m, await amounts.SumAsync(x => x));
            Assert.Equal(69m, await amounts.AverageAsync(x => x));
            Assert.Equal(3, (await amounts.AllAsync()).Count());
            var entity = await queries.ForGeneric<UserBalance>().Where(new Predicate<UserBalance>(x => x.UserId == 2)).FirstOrDefaultAsync();
            Assert.Equal(7m, entity.Balance);
            Assert.Null(await queries.ForGeneric<UserBalance>().Where(new Predicate<UserBalance>(x => x.UserId == 99)).FirstOrDefaultAsync());
            var mutable = await queries.ForGeneric<UserBalance>().OrderBy(x => x.UserId)
                .Select(x => new MutableBalance { UserId = x.UserId, Balance = x.Balance }).FirstOrDefaultAsync();
            Assert.Equal(1, mutable.UserId);
            Assert.Equal(100m, mutable.Balance);
            Assert.Equal(1, await queries.ForGeneric<SimpleMessageResult>().Where(new Predicate<SimpleMessageResult>(x => x.Body == null)).CountAsync());
            Assert.Equal(1, await queries.ForGeneric<SimpleMessageResult>().Where(new Predicate<SimpleMessageResult>(x => x.Body.Contains("ent"))).CountAsync());
            Assert.Equal(1, await queries.ForGeneric<SimpleMessageResult>().Where(new Predicate<SimpleMessageResult>(x => x.Body != null && x.Body.Length == 4)).CountAsync());
            await Assert.ThrowsAsync<RemoteCqrsException>(async () => await queries.ForGeneric<UserBalance>().Select(x => x.Id).AllAsync());
            await Assert.ThrowsAsync<RemoteCqrsException>(async () => await queries.ForGeneric<SimpleMessageResult>().AllAsync());
            Assert.Throws<InvalidOperationException>(() => queries.ForGeneric<UserBalance>().Select(x => new Unregistered(x.UserId)));
        }
        finally { await worker.StopAsync(); }
    }

    public sealed class MutableBalance
    {
        public int UserId { get; set; }
        public decimal Balance { get; set; }
    }
    public sealed record Unregistered(int Id);
    private sealed class Predicate<T>(Expression<Func<T, bool>> expression) : Specification<T>
    {
        public override Expression<Func<T, bool>> ToExpression() => expression;
    }
}
