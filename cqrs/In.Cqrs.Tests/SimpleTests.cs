using In.Cqrs.Simple;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace In.Cqrs.Tests;

public sealed class SimpleTests
{
    [Fact]
    public async Task CommandAndQueryUseRequestScopeAndPipeline()
    {
        var services = new ServiceCollection();
        services.AddSimpleCqrs();
        Registrations.Handlers(services, "simple");
        await using var container = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        await using var scope = container.CreateAsyncScope();
        var dispatcher = scope.ServiceProvider.GetRequiredService<IRequestDispatcher>();
        var scopedId = scope.ServiceProvider.GetRequiredService<ScopedMarker>().Id;

        var command = await dispatcher.SendAsync(new Create("hello"));
        Assert.Equal("first(second(hello))", command.Value);
        Assert.Equal(scopedId, command.ScopeId);
        Assert.Equal(new Answer("query", scopedId), await dispatcher.AskAsync(new Read("query")));
        Assert.Null(await dispatcher.AskAsync(new Empty()));
        Assert.Equal(Unit.Value, await dispatcher.SendAsync(new Complete()));
        await Assert.ThrowsAsync<InvalidOperationException>(() => dispatcher.SendAsync(new Fail()));
    }

    [Fact]
    public async Task CancellationIsPassedToHandler()
    {
        var services = new ServiceCollection();
        services.AddSimpleCqrs();
        Registrations.Handlers(services, "simple");
        await using var container = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        await using var scope = container.CreateAsyncScope();
        var dispatcher = scope.ServiceProvider.GetRequiredService<IRequestDispatcher>();
        var probe = container.GetRequiredService<Probe>();
        using var cancellation = new CancellationTokenSource();

        var task = dispatcher.AskAsync(new Slow(10_000), cancellation.Token);
        await probe.Started.Task.WaitAsync(TimeSpan.FromSeconds(2));
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        Assert.Equal(1, probe.Cancelled);
    }

    [Fact]
    public void DuplicateRoutesAndTransportAreRejected()
    {
        var services = new ServiceCollection();
        services.AddSimpleCqrs();
        Assert.Throws<InvalidOperationException>(() => services.AddSimpleCqrs());
        services.AddCommand<Create, Answer>("duplicate");
        services.AddQuery<Read, Answer>("duplicate");
        using var container = services.BuildServiceProvider();
        Assert.Throws<InvalidOperationException>(() => container.GetRequiredService<RequestRegistry>());
    }
}
