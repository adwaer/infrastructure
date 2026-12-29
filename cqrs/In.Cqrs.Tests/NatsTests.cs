using In.Cqrs.Nats;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NATS.Client.Core;
using Xunit;

namespace In.Cqrs.Tests;

[Trait("Category", "Integration")]
public sealed class NatsTests
{
    private static string BrokerUrl =>
        Environment.GetEnvironmentVariable("NATS_TEST_URL") ?? "nats://127.0.0.1:4222";

    [Fact]
    public async Task BothRequestKindsUseRemoteScopeAndPipeline()
    {
        var prefix = "cqrs.test." + Guid.NewGuid().ToString("N");
        var options = new NatsCqrsOptions { Url = BrokerUrl, RequestTimeout = TimeSpan.FromSeconds(5) };
        using var host = CreateHost(prefix, options);
        await host.StartAsync();
        try
        {
            await using var client = CreateClient(prefix, options);
            await using var scope = client.CreateAsyncScope();
            var dispatcher = scope.ServiceProvider.GetRequiredService<IRequestDispatcher>();
            var command = await dispatcher.SendAsync(new Create("hello"));
            var query = await dispatcher.AskAsync(new Read("query"));
            Assert.Equal("first(second(hello))", command.Value);
            Assert.Equal("query", query.Value);
            Assert.NotEqual(Guid.Empty, command.ScopeId);
            Assert.NotEqual(command.ScopeId, query.ScopeId);
            Assert.Null(await dispatcher.AskAsync(new Empty()));
            Assert.Equal(Unit.Value, await dispatcher.SendAsync(new Complete()));
            var error = await Assert.ThrowsAsync<RemoteCqrsException>(() => dispatcher.SendAsync(new Fail()));
            Assert.Equal("handler_failed", error.Code);
            Assert.DoesNotContain("private implementation detail", error.Message);
            await Assert.ThrowsAsync<NatsNoRespondersException>(() => dispatcher.AskAsync(new Unhandled()));
        }
        finally { await host.StopAsync(); }
    }

    [Fact]
    public async Task ConcurrentRequestsAreBoundedAndCorrelated()
    {
        var prefix = "cqrs.test." + Guid.NewGuid().ToString("N");
        var options = new NatsCqrsOptions { Url = BrokerUrl, RequestTimeout = TimeSpan.FromSeconds(10), MaxConcurrencyPerSubject = 4 };
        using var host = CreateHost(prefix, options);
        await host.StartAsync();
        try
        {
            await using var client = CreateClient(prefix, options);
            await using var scope = client.CreateAsyncScope();
            var dispatcher = scope.ServiceProvider.GetRequiredService<IRequestDispatcher>();
            var values = Enumerable.Range(20, 40).ToArray();
            var replies = await Task.WhenAll(values.Select(value => dispatcher.AskAsync(new Slow(value))));
            Assert.Equal(values, replies);
            Assert.InRange(host.Services.GetRequiredService<Probe>().Maximum, 2, 4);
        }
        finally { await host.StopAsync(); }
    }

    [Fact]
    public async Task QueueGroupDistributesEachRequestToOneReplica()
    {
        var prefix = "cqrs.test." + Guid.NewGuid().ToString("N");
        var options = new NatsCqrsOptions { Url = BrokerUrl, RequestTimeout = TimeSpan.FromSeconds(10), MaxConcurrencyPerSubject = 4 };
        using var first = CreateHost(prefix, options);
        using var second = CreateHost(prefix, options);
        await first.StartAsync();
        await second.StartAsync();
        try
        {
            await using var client = CreateClient(prefix, options);
            await using var scope = client.CreateAsyncScope();
            var dispatcher = scope.ServiceProvider.GetRequiredService<IRequestDispatcher>();
            var replies = await Task.WhenAll(Enumerable.Range(10, 64).Select(value => dispatcher.AskAsync(new Slow(value))));
            Assert.Equal(Enumerable.Range(10, 64), replies);
            var firstCount = first.Services.GetRequiredService<Probe>().Completed;
            var secondCount = second.Services.GetRequiredService<Probe>().Completed;
            Assert.True(firstCount > 0 && secondCount > 0);
            Assert.Equal(64, firstCount + secondCount);
        }
        finally
        {
            await second.StopAsync();
            await first.StopAsync();
        }
    }

    [Fact]
    public async Task CallerCancellationAndDeadlineDoNotBlockThreads()
    {
        var prefix = "cqrs.test." + Guid.NewGuid().ToString("N");
        var options = new NatsCqrsOptions { Url = BrokerUrl, RequestTimeout = TimeSpan.FromMilliseconds(900) };
        using var host = CreateHost(prefix, options);
        await host.StartAsync();
        try
        {
            await using var client = CreateClient(prefix, options);
            await using var scope = client.CreateAsyncScope();
            var dispatcher = scope.ServiceProvider.GetRequiredService<IRequestDispatcher>();
            var probe = host.Services.GetRequiredService<Probe>();
            using var cancellation = new CancellationTokenSource();
            var request = dispatcher.AskAsync(new Slow(30_000), cancellation.Token);
            await probe.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request);
            await Assert.ThrowsAsync<TimeoutException>(() => dispatcher.AskAsync(new Slow(30_000)));
            for (var attempt = 0; attempt < 30 && probe.Cancelled < 2; attempt++)
                await Task.Delay(50);
            Assert.Equal(2, probe.Cancelled);
            Assert.Equal("healthy", (await dispatcher.AskAsync(new Read("healthy"))).Value);
        }
        finally { await host.StopAsync(); }
    }

    [Fact]
    public async Task NestedRequestsCompleteUnderBurstWithoutStarvingOtherSubjects()
    {
        var prefix = "cqrs.test." + Guid.NewGuid().ToString("N");
        var options = new NatsCqrsOptions
        {
            Url = BrokerUrl, RequestTimeout = TimeSpan.FromSeconds(10),
            MaxConcurrencyPerSubject = 4, PendingMessagesPerSubject = 32, MaxInFlightPerSubject = 32
        };
        using var host = CreateHost(prefix, options);
        await host.StartAsync();
        try
        {
            await using var client = CreateClient(prefix, options);
            await using var scope = client.CreateAsyncScope();
            var dispatcher = scope.ServiceProvider.GetRequiredService<IRequestDispatcher>();
            var values = Enumerable.Range(0, 1000).Select(value => value.ToString()).ToArray();
            var replies = Task.WhenAll(values.Select(value => dispatcher.AskAsync(new Nested(value))));
            Assert.Equal("healthy", (await dispatcher.AskAsync(new Read("healthy"))).Value);
            Assert.Equal(values, await replies);
        }
        finally { await host.StopAsync(); }
    }

    [Fact]
    public async Task FullSubscriptionReturnsOverloadAndOversizeReturnsExplicitError()
    {
        var prefix = "cqrs.test." + Guid.NewGuid().ToString("N");
        var options = new NatsCqrsOptions
        {
            Url = BrokerUrl, RequestTimeout = TimeSpan.FromSeconds(5),
            MaxConcurrencyPerSubject = 1, PendingMessagesPerSubject = 4, MaxInFlightPerSubject = 64
        };
        using var host = CreateHost(prefix, options);
        await host.StartAsync();
        try
        {
            await using var client = CreateClient(prefix, options);
            await using var scope = client.CreateAsyncScope();
            var dispatcher = scope.ServiceProvider.GetRequiredService<IRequestDispatcher>();
            var requests = Enumerable.Range(0, 64).Select(async _ =>
            {
                try { await dispatcher.AskAsync(new Slow(100)); return "success"; }
                catch (RemoteCqrsException error) { return error.Code; }
            }).ToArray();
            Assert.Equal("healthy", (await dispatcher.AskAsync(new Read("healthy"))).Value);
            var results = await Task.WhenAll(requests);
            Assert.Contains("overloaded", results);
            Assert.Contains("success", results);
            Assert.All(results, result => Assert.Contains(result, new[] { "success", "overloaded" }));
            var error = await Assert.ThrowsAsync<RemoteCqrsException>(() => dispatcher.AskAsync(new Large(2_000_000)));
            Assert.Equal("response_too_large", error.Code);
        }
        finally { await host.StopAsync(); }
    }

    private static IHost CreateHost(string prefix, NatsCqrsOptions options)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddNatsCqrs(options).AddNatsCqrsResponders();
        Registrations.Handlers(builder.Services, prefix);
        return builder.Build();
    }

    private static ServiceProvider CreateClient(string prefix, NatsCqrsOptions options)
    {
        var services = new ServiceCollection().AddNatsCqrs(options);
        Registrations.Client(services, prefix);
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }
}
