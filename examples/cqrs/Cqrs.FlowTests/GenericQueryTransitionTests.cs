using System.Linq.Expressions;
using AutoMapper;
using In.Cqrs.Nats;
using In.Cqrs.Nats.Queries;
using In.DataAccess.EfCore.Config;
using In.DataAccess.Entity;
using In.DataAccess.Queries;
using In.DataMapping.Automapper.Config;
using In.Specifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Xunit;

namespace Cqrs.FlowTests;

public sealed class GenericQueryTransitionTests
{
    [Fact]
    public async Task SimplePreservesQueryAcrossEntityTransitions()
    {
        var services = new ServiceCollection();
        AddDatabase(services);
        await using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        try
        {
            await SeedAsync(provider);
            await using var scope = provider.CreateAsyncScope();
            await VerifyTransitions(scope.ServiceProvider.GetRequiredService<IQueryBuilder>());
        }
        finally { await DeleteTestDatabaseAsync(provider); }
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task NatsPreservesQueryAcrossEntityTransitions()
    {
        var url = Environment.GetEnvironmentVariable("NATS_TEST_URL") ?? "nats://127.0.0.1:4222";
        var options = new NatsCqrsOptions { Url = url, QueueGroup = "transition-test" };
        var subject = $"cqrs.generic-query.transition.{Guid.NewGuid():N}";
        var hostBuilder = Host.CreateApplicationBuilder();
        AddDatabase(hostBuilder.Services);
        hostBuilder.Services.AddNatsCqrs(options).AddNatsCqrsResponders()
            .AddNatsGenericQueries(CreateCatalog(), respond: true, useRemoteBuilder: false, subject: subject);
        using var worker = hostBuilder.Build();
        try
        {
            await SeedAsync(worker.Services);
            await worker.StartAsync();
            var clientServices = new ServiceCollection();
            clientServices.AddLogging();
            // Deliberately more permissive client: the worker must still reject this navigation.
            var clientCatalog = CreateCatalog().AddNavigation<Entry, Account>(entry => entry.AlternateAccount);
            clientServices.AddNatsCqrs(options).AddNatsGenericQueries(clientCatalog, subject: subject);
            await using var client = clientServices.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
            await using var scope = client.CreateAsyncScope();
            var queries = scope.ServiceProvider.GetRequiredService<IQueryBuilder>();
            await VerifyTransitions(queries);

            await Assert.ThrowsAsync<RemoteCqrsException>(async () =>
                await queries.ForGeneric<Entry>().SwitchEntity(entry => entry.AlternateAccount).CountAsync());
            await Assert.ThrowsAsync<RemoteCqrsException>(async () =>
                await queries.ForGeneric<Entry>().SwitchEntity(entry => entry.Account).Select(account => account.OwnerId).AllAsync());
            await Assert.ThrowsAsync<RemoteCqrsException>(async () =>
                await queries.ForGeneric<Entry>().SwitchEntity(entry => entry.Account.Owner).AllAsync());
            Assert.Throws<InvalidOperationException>(() => queries.ForGeneric<Entry>().OfType<Refund>());
            Assert.Throws<NotSupportedException>(() => queries.ForGeneric<Entry>().SwitchEntity(entry => entry.Credit > 0 ? entry.Account : entry.AlternateAccount));
        }
        finally
        {
            try { await worker.StopAsync(); }
            finally { await DeleteTestDatabaseAsync(worker.Services); }
        }
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task AutomaticCatalogDiscoversModelAndMappingsAndHonorsWorkerExclusions()
    {
        var url = Environment.GetEnvironmentVariable("NATS_TEST_URL") ?? "nats://127.0.0.1:4222";
        var options = new NatsCqrsOptions { Url = url, QueueGroup = "automatic-catalog-test" };
        var subject = $"cqrs.generic-query.discovery.{Guid.NewGuid():N}";
        using var worker = BuildDiscoveredWorker(options, subject, catalog => catalog
            .ExcludeEntity<Refund>()
            .ExcludeProperty<Account>(account => account.OwnerId)
            .ExcludeNavigation<Entry>(entry => entry.AlternateAccount)
            .ExcludeProjection<Owner, HiddenOwnerRow>()
            .AllowEntityResults<Owner>());
        try
        {
            await SeedAsync(worker.Services);
            await worker.StartAsync();
            await using var client = CreateDiscoveredClient(options, subject);
            await using var scope = client.CreateAsyncScope();
            Assert.Null(scope.ServiceProvider.GetService<DbContext>());
            var queries = scope.ServiceProvider.GetRequiredService<IQueryBuilder>();

            // No entity, navigation or projection is manually registered on either peer.
            var accounts = queries.ForGeneric<Entry>().OfType<Payment>().OrderBy(payment => payment.Id)
                .SwitchEntity(payment => payment.Account);
            Assert.Equal(new[] { 10, 20, 10 }, await accounts.Select(account => account.Id).AllAsync());
            var page = await accounts.OrderBy(account => account.Id).ProjectTo<AccountRow>().PagedAsync(1, 2);
            Assert.Equal(3, page.TotalItemCount);
            Assert.Equal(new[] { new AccountRow(10, 20), new AccountRow(10, 20) }, page.ToArray());
            Assert.Equal(110m, await accounts.SumAsync(account => account.Balance));
            var premium = queries.ForGeneric<Entry>().SwitchEntity(entry => entry.Account).OfType<PremiumAccount>();
            Assert.Equal(3, await premium.CountAsync());
            var owner = await queries.ForGeneric<Entry>().Where(new Predicate<Entry>(entry => entry.Id == 5))
                .SwitchEntity(entry => entry.Account.Owner).FirstOrDefaultAsync();
            Assert.Equal("Charlie", owner.Name);
            var mappedOwner = await queries.ForGeneric<Account>().Where(new Predicate<Account>(account => account.Id == 20))
                .ProjectTo<AccountOwnerRow>().FirstOrDefaultAsync();
            Assert.Equal(new AccountOwnerRow(20, "Bob"), mappedOwner);

            await Assert.ThrowsAsync<InvalidOperationException>(async () => await queries.ForGeneric<Entry>().OfType<Refund>().CountAsync());
            await Assert.ThrowsAsync<InvalidOperationException>(async () => await queries.ForGeneric<Account>().Select(account => account.OwnerId).AllAsync());
            await Assert.ThrowsAsync<InvalidOperationException>(async () => await queries.ForGeneric<PremiumAccount>().Select(account => account.OwnerId).AllAsync());
            await Assert.ThrowsAsync<InvalidOperationException>(async () => await queries.ForGeneric<Entry>().OfType<Payment>().SwitchEntity(payment => payment.AlternateAccount).CountAsync());
            await Assert.ThrowsAsync<InvalidOperationException>(async () => await queries.ForGeneric<Account>().ProjectTo<AccountPrivateRow>().AllAsync());
            await Assert.ThrowsAsync<InvalidOperationException>(async () => await queries.ForGeneric<Owner>().ProjectTo<HiddenOwnerRow>().AllAsync());
            await Assert.ThrowsAsync<InvalidOperationException>(async () => await queries.ForGeneric<Account>().AllAsync());

            // A client can construct its own catalog, but the automatic worker still enforces its own rules.
            var rogueCatalog = new GenericQueryCatalog()
                .AddEntity<Account>(Alias<Account>(), true, nameof(Account.OwnerId), nameof(Account.Balance))
                .AddProjection<Account, AccountPrivateRow>(Alias<AccountPrivateRow>())
                .AddEntity<Entry>(Alias<Entry>(), false, nameof(Entry.Id))
                .AddNavigation<Entry, Account>(entry => entry.AlternateAccount);
            var rogueServices = new ServiceCollection();
            rogueServices.AddLogging();
            rogueServices.AddNatsCqrs(options).AddNatsGenericQueries(rogueCatalog, subject: subject);
            await using var rogueClient = rogueServices.BuildServiceProvider();
            await using var rogueScope = rogueClient.CreateAsyncScope();
            var rogueQueries = rogueScope.ServiceProvider.GetRequiredService<IQueryBuilder>();
            await Assert.ThrowsAsync<RemoteCqrsException>(async () => await rogueQueries.ForGeneric<Account>().Select(account => account.OwnerId).AllAsync());
            await Assert.ThrowsAsync<RemoteCqrsException>(async () => await rogueQueries.ForGeneric<Account>().ProjectTo<AccountPrivateRow>().AllAsync());
            await Assert.ThrowsAsync<RemoteCqrsException>(async () => await rogueQueries.ForGeneric<Entry>().SwitchEntity(entry => entry.AlternateAccount).CountAsync());
            await Assert.ThrowsAsync<RemoteCqrsException>(async () => await rogueQueries.ForGeneric<Account>().AllAsync());
        }
        finally
        {
            try { await worker.StopAsync(); }
            finally { await DeleteTestDatabaseAsync(worker.Services); }
        }
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task ApiRefreshesCachedCatalogWhenWorkerPolicyChanges()
    {
        var url = Environment.GetEnvironmentVariable("NATS_TEST_URL") ?? "nats://127.0.0.1:4222";
        var options = new NatsCqrsOptions { Url = url, QueueGroup = "versioned-catalog-test" };
        var subject = $"cqrs.generic-query.version.{Guid.NewGuid():N}";
        await using var client = CreateDiscoveredClient(options, subject);
        await using var scope = client.CreateAsyncScope();
        var queries = scope.ServiceProvider.GetRequiredService<IQueryBuilder>();
        using (var first = BuildDiscoveredWorker(options, subject))
        {
            try
            {
                await SeedAsync(first.Services);
                await first.StartAsync();
                var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => queries.ForGeneric<Account>().CountAsync()));
                Assert.All(results, count => Assert.Equal(3, count));
                Assert.Equal(130m, await queries.ForGeneric<Account>().SumAsync(account => account.Balance));
            }
            finally
            {
                try { await first.StopAsync(); }
                finally { await DeleteTestDatabaseAsync(first.Services); }
            }
        }
        // Same subject and a still-valid API cache; the new worker rejects the old catalog version before executing.
        using var second = BuildDiscoveredWorker(options, subject, catalog => catalog.ExcludeProperty<Account>(account => account.Balance));
        try
        {
            await SeedAsync(second.Services);
            await second.StartAsync();
            await Assert.ThrowsAsync<InvalidOperationException>(async () => await queries.ForGeneric<Account>().SumAsync(account => account.Balance));
            Assert.Equal(3, await queries.ForGeneric<Account>().CountAsync());
            await Assert.ThrowsAsync<InvalidOperationException>(async () => await queries.ForGeneric<Account>().ProjectTo<AccountRow>().AllAsync());
        }
        finally
        {
            try { await second.StopAsync(); }
            finally { await DeleteTestDatabaseAsync(second.Services); }
        }
        using var third = BuildDiscoveredWorker(options, subject);
        try
        {
            await SeedAsync(third.Services);
            await third.StartAsync();
            // A previously excluded field is now available; validation on a stale cache refreshes it once.
            Assert.Equal(130m, await queries.ForGeneric<Account>().SumAsync(account => account.Balance));
            Assert.Equal(3, (await queries.ForGeneric<Account>().ProjectTo<AccountRow>().AllAsync()).Count());
        }
        finally
        {
            try { await third.StopAsync(); }
            finally { await DeleteTestDatabaseAsync(third.Services); }
        }
    }

    private static string Alias<T>() => $"{typeof(T).Assembly.GetName().Name}:{typeof(T).FullName}";

    private static IHost BuildDiscoveredWorker(NatsCqrsOptions options, string subject, Action<GenericQueryDiscoveryOptions> configure = null)
    {
        var builder = Host.CreateApplicationBuilder();
        AddDatabase(builder.Services);
        builder.Services.AddNatsCqrs(options).AddNatsCqrsResponders()
            .AddNatsGenericQueries(configure, respond: true, useRemoteBuilder: false, subject: subject);
        return builder.Build();
    }

    private static ServiceProvider CreateDiscoveredClient(NatsCqrsOptions options, string subject)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddNatsCqrs(options).AddNatsGenericQueries(catalog => catalog.CatalogCacheDuration = TimeSpan.FromHours(1), subject: subject);
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    private static GenericQueryCatalog CreateCatalog() => new GenericQueryCatalog()
        .AddEntity<Entry>("entry", false, nameof(Entry.Id), nameof(Entry.Credit))
        .AddEntity<Payment>("payment", false, nameof(Payment.Id), nameof(Payment.Credit), nameof(Payment.Fee), nameof(Payment.Discount))
        .AddEntity<Account>("account", true, nameof(Account.Id), nameof(Account.Balance))
        .AddEntity<PremiumAccount>("premium-account", true, nameof(PremiumAccount.Id), nameof(PremiumAccount.Balance), nameof(PremiumAccount.Limit))
        .AddEntity<Owner>("owner", false, nameof(Owner.Id), nameof(Owner.Name))
        .AddProjection<Account, AccountRow>("account-row")
        .AddNavigation<Entry, Account>(entry => entry.Account)
        .AddNavigation<Entry, Account>(entry => entry.OptionalAccount)
        .AddNavigation<Payment, Account>(payment => payment.Account)
        .AddNavigation<Account, Owner>(account => account.Owner)
        .AddNavigation<Entry, Owner>(entry => entry.Account.Owner);

    private static void AddDatabase(IServiceCollection services)
    {
        var database = $"cqrs_transition_{Guid.NewGuid():N}";
        var postgresUrl = Environment.GetEnvironmentVariable("CQRS_TEST_POSTGRES_URL");
        if (string.IsNullOrWhiteSpace(postgresUrl))
            services.AddDbContext<TransitionContext>(options => options.UseInMemoryDatabase(database));
        else
        {
            var connection = new NpgsqlConnectionStringBuilder(postgresUrl) { Database = database, Pooling = false };
            services.AddDbContext<TransitionContext>(options => options.UseNpgsql(connection.ConnectionString));
        }
        services.AddEfCoreServices<TransitionContext>(typeof(TransitionContext).Assembly);
        services.AddMappingServices(typeof(TransitionMapping).Assembly);
    }

    private static async Task SeedAsync(IServiceProvider provider)
    {
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TransitionContext>();
        await db.Database.EnsureCreatedAsync();
        var first = new Account { Id = 10, Balance = 20, Owner = new Owner { Id = 1, Name = "Alice" } };
        var second = new PremiumAccount { Id = 20, Balance = 70, Limit = 100, Owner = new Owner { Id = 2, Name = "Bob" } };
        var third = new PremiumAccount { Id = 30, Balance = 40, Limit = 200, Owner = new Owner { Id = 3, Name = "Charlie" } };
        db.Entries.AddRange(
            new Payment { Id = 1, Credit = 100, Fee = 4, Discount = 2, Account = first, AlternateAccount = second, OptionalAccount = second },
            new Refund { Id = 2, Credit = 90, Account = second, AlternateAccount = first },
            new Payment { Id = 3, Credit = 60, Fee = 3, Account = second, AlternateAccount = first },
            new Payment { Id = 4, Credit = 10, Fee = 1, Account = first, AlternateAccount = third },
            new Refund { Id = 5, Credit = 200, Account = third, AlternateAccount = first });
        await db.SaveChangesAsync();
    }

    private static async Task DeleteTestDatabaseAsync(IServiceProvider provider)
    {
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TransitionContext>();
        if (db.Database.IsRelational()) await db.Database.EnsureDeletedAsync();
    }

    private static async Task VerifyTransitions(IQueryBuilder queries)
    {
        // Source predicates and ordering stay in the underlying query after narrowing and navigation.
        var source = queries.ForGeneric<Entry>().Where(new Predicate<Entry>(entry => entry.Credit >= 50));
        var payments = source.OrderBy(entry => entry.Credit, descending: true).OfType<Payment>();
        var accounts = payments.Where(new Predicate<Payment>(payment => payment.Fee >= 3))
            .SwitchEntity(payment => payment.Account);
        Assert.Equal(new[] { 10, 20 }, await accounts.Select(account => account.Id).AllAsync());
        var page = await accounts.OrderBy(account => account.Balance, descending: true)
            .ThenBy(account => account.Id).ProjectTo<AccountRow>().PagedAsync(1, 1);
        Assert.Equal(2, page.TotalItemCount);
        Assert.Equal(new AccountRow(20, 70), Assert.Single(page));
        Assert.Equal(90m, await accounts.SumAsync(account => account.Balance));

        // A switched branch must not inherit later filters applied to the original builder.
        source.Where(new Predicate<Entry>(entry => entry.Credit > 90));
        Assert.Equal(2, await source.CountAsync());
        Assert.Equal(2, await payments.CountAsync());
        Assert.Equal(1, await queries.ForGeneric<Entry>().OfType<Payment>()
            .Where(new Predicate<Payment>(payment => payment.Discount.HasValue && payment.Discount.Value > 0)).CountAsync());

        var repeated = queries.ForGeneric<Entry>().OfType<Payment>().OrderBy(payment => payment.Id)
            .SwitchEntity(payment => payment.Account);
        Assert.Equal(new[] { 10, 20, 10 }, await repeated.Select(account => account.Id).AllAsync());
        Assert.Equal(110m, await repeated.SumAsync(account => account.Balance));
        Assert.Equal(3, await repeated.CountAsync());
        var firstAccount = await repeated.FirstOrDefaultAsync();
        Assert.Equal(10, firstAccount.Id);

        var premium = queries.ForGeneric<Entry>().Where(new Predicate<Entry>(entry => entry.Credit >= 50))
            .SwitchEntity(entry => entry.Account).OfType<PremiumAccount>()
            .Where(new Predicate<PremiumAccount>(account => account.Limit >= 100));
        Assert.Equal(new[] { 20, 20, 30 }, await premium.OrderBy(account => account.Id).Select(account => account.Id).AllAsync());
        Assert.Equal(400m, await premium.SumAsync(account => account.Limit));
        var premiumEntity = await premium.FirstOrDefaultAsync();
        Assert.IsType<PremiumAccount>(premiumEntity);
        Assert.True(premiumEntity.Limit >= 100);

        var optional = queries.ForGeneric<Entry>().Where(new Predicate<Entry>(entry => entry.Id == 2))
            .SwitchEntity(entry => entry.OptionalAccount);
        Assert.Null(await optional.FirstOrDefaultAsync());
        Assert.Equal(1, await optional.CountAsync());
        Assert.Equal(0, await optional.OfType<PremiumAccount>().CountAsync());

        var owners = queries.ForGeneric<Entry>().OfType<Payment>().SwitchEntity(payment => payment.Account)
            .Where(new Predicate<Account>(account => account.Balance > 30)).SwitchEntity(account => account.Owner);
        Assert.Equal("Bob", await owners.Select(owner => owner.Name).FirstOrDefaultAsync());
        var directPath = queries.ForGeneric<Entry>().Where(new Predicate<Entry>(entry => entry.Id == 5))
            .SwitchEntity(entry => entry.Account.Owner);
        Assert.Equal("Charlie", await directPath.Select(owner => owner.Name).FirstOrDefaultAsync());

        var empty = queries.ForGeneric<Entry>().Where(new Predicate<Entry>(entry => entry.Credit > 1000))
            .OfType<Payment>().SwitchEntity(payment => payment.Account);
        Assert.Equal(0, await empty.CountAsync());
        Assert.Null(await empty.FirstOrDefaultAsync());
    }

    private sealed class Predicate<T>(Expression<Func<T, bool>> expression) : Specification<T>
    {
        public override Expression<Func<T, bool>> ToExpression() => expression;
    }

    public class Entry : HasKey
    {
        public decimal Credit { get; set; }
        public int AccountId { get; set; }
        public Account Account { get; set; }
        public int AlternateAccountId { get; set; }
        public Account AlternateAccount { get; set; }
        public int? OptionalAccountId { get; set; }
        public Account OptionalAccount { get; set; }
    }
    public sealed class Payment : Entry
    {
        public decimal Fee { get; set; }
        public decimal? Discount { get; set; }
    }
    public sealed class Refund : Entry { }
    public class Account : HasKey
    {
        public decimal Balance { get; set; }
        public int OwnerId { get; set; }
        public Owner Owner { get; set; }
    }
    public sealed class PremiumAccount : Account { public decimal Limit { get; set; } }
    public sealed class Owner : HasKey { public string Name { get; set; } }
    public sealed record AccountRow(int Id, decimal Balance);
    public sealed record AccountPrivateRow(int Id, int OwnerId);
    public sealed record HiddenOwnerRow(int Id, string Name);
    public sealed record AccountOwnerRow(int Id, string OwnerName);

    public sealed class TransitionContext(DbContextOptions<TransitionContext> options) : DbContext(options)
    {
        public DbSet<Entry> Entries { get; set; }
        public DbSet<Payment> Payments { get; set; }
        public DbSet<Refund> Refunds { get; set; }
        public DbSet<Account> Accounts { get; set; }
        public DbSet<PremiumAccount> PremiumAccounts { get; set; }
        public DbSet<Owner> Owners { get; set; }

        protected override void OnModelCreating(ModelBuilder model)
        {
            model.Entity<Entry>().HasOne(entry => entry.Account).WithMany().HasForeignKey(entry => entry.AccountId);
            model.Entity<Entry>().HasOne(entry => entry.AlternateAccount).WithMany().HasForeignKey(entry => entry.AlternateAccountId);
            model.Entity<Entry>().HasOne(entry => entry.OptionalAccount).WithMany().HasForeignKey(entry => entry.OptionalAccountId);
        }
    }

    public sealed class TransitionMapping : Profile
    {
        public TransitionMapping()
        {
            CreateMap<Account, AccountRow>();
            CreateMap<Account, AccountPrivateRow>();
            CreateMap<Owner, HiddenOwnerRow>();
            CreateMap<Account, AccountOwnerRow>()
                .ForCtorParam(nameof(AccountOwnerRow.OwnerName), options => options.MapFrom(account => account.Owner.Name));
        }
    }
}
