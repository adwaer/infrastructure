using Cqrs.Domain.Features.Ordering.Models;
using Cqrs.Domain.Features.Ordering.Specifications;
using Cqrs.Domain.Models;
using Ef.Dal;
using In.DataAccess.Queries;
using In.DataAccess.Repository.Abstract;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Web.Infrastructure;
using Xunit;

namespace Cqrs.FlowTests;

public sealed class GenericQueryBuilderTests
{
    [Fact]
    public async Task OneFacadeCreatesIndependentQueriesForDifferentEntities()
    {
        var services = new ServiceCollection();
        services.AddBalanceHandlers(new ConfigurationBuilder().Build());
        await using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EfCtx>();
        Assert.Same(db, scope.ServiceProvider.GetRequiredService<DbContext>());
        Assert.Same(scope.ServiceProvider.GetRequiredService<IDataSetUow>(), scope.ServiceProvider.GetRequiredService<IDataSetUow>());
        Assert.Single(scope.ServiceProvider.GetServices<AutoMapper.IConfigurationProvider>());
        db.UserBalances.AddRange(new UserBalance { UserId = 1, Balance = 100 }, new UserBalance { UserId = 2, Balance = 7 });
        db.SimpleMessageResults.Add(new SimpleMessageResult { Body = "test" });
        await db.SaveChangesAsync();

        var queries = scope.ServiceProvider.GetRequiredService<IQueryBuilder>();
        var filtered = queries.ForGeneric<UserBalance>().Where(UserBalanceSpecifications.ForUser(1));
        var all = queries.ForGeneric<UserBalance>();
        Assert.NotSame(filtered, all);
        Assert.Equal(1, await filtered.CountAsync());
        Assert.Equal(2, await all.CountAsync());
        Assert.Equal(1, await queries.ForGeneric<SimpleMessageResult>().CountAsync());
    }
}
