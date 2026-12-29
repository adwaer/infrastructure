using In.Cqrs;
using Microsoft.Extensions.DependencyInjection;

namespace In.Cqrs.Tests;

public sealed record Create(string Value) : ICommand<Answer>;
public sealed record Read(string Value) : IQuery<Answer>;
public sealed record Empty : IQuery<string?>;
public sealed record Complete : ICommand<Unit>;
public sealed record Nested(string Value) : IQuery<string>;
public sealed record Large(int Size) : IQuery<string>;
public sealed record Slow(int Milliseconds) : IQuery<int>;
public sealed record Fail : ICommand<Unit>;
public sealed record Unhandled : IQuery<int>;

public sealed record Answer(string Value, Guid ScopeId);

public sealed class ScopedMarker
{
    public Guid Id { get; } = Guid.NewGuid();
}

public sealed class CreateHandler(ScopedMarker marker) : ICommandHandler<Create, Answer>
{
    public Task<Answer> HandleAsync(Create request, CancellationToken cancellationToken) =>
        Task.FromResult(new Answer(request.Value, marker.Id));
}

public sealed class ReadHandler(ScopedMarker marker) : IQueryHandler<Read, Answer>
{
    public Task<Answer> HandleAsync(Read request, CancellationToken cancellationToken) =>
        Task.FromResult(new Answer(request.Value, marker.Id));
}

public sealed class NestedHandler(IRequestDispatcher dispatcher) : IQueryHandler<Nested, string>
{
    public async Task<string> HandleAsync(Nested request, CancellationToken cancellationToken) =>
        (await dispatcher.AskAsync(new Read(request.Value), cancellationToken)).Value;
}

public sealed class LargeHandler : IQueryHandler<Large, string>
{
    public Task<string> HandleAsync(Large request, CancellationToken cancellationToken) =>
        Task.FromResult(new string('x', request.Size));
}

public sealed class EmptyHandler : IQueryHandler<Empty, string?>
{
    public Task<string?> HandleAsync(Empty request, CancellationToken cancellationToken) => Task.FromResult<string?>(null);
}

public sealed class CompleteHandler : ICommandHandler<Complete, Unit>
{
    public Task<Unit> HandleAsync(Complete request, CancellationToken cancellationToken) => Task.FromResult(Unit.Value);
}

public sealed class FailHandler : ICommandHandler<Fail, Unit>
{
    public Task<Unit> HandleAsync(Fail request, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("private implementation detail");
}

public sealed class Probe
{
    private int active;
    private int maximum;
    private int cancelled;
    private int completed;
    public int Maximum => Volatile.Read(ref maximum);
    public int Cancelled => Volatile.Read(ref cancelled);
    public int Completed => Volatile.Read(ref completed);
    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public void Enter()
    {
        var count = Interlocked.Increment(ref active);
        int observed;
        do { observed = Volatile.Read(ref maximum); }
        while (count > observed && Interlocked.CompareExchange(ref maximum, count, observed) != observed);
        Started.TrySetResult();
    }

    public void Exit() => Interlocked.Decrement(ref active);
    public void Cancel() => Interlocked.Increment(ref cancelled);
    public void Complete() => Interlocked.Increment(ref completed);
}

public sealed class SlowHandler(Probe probe) : IQueryHandler<Slow, int>
{
    public async Task<int> HandleAsync(Slow request, CancellationToken cancellationToken)
    {
        probe.Enter();
        try
        {
            await Task.Delay(request.Milliseconds, cancellationToken);
            probe.Complete();
            return request.Milliseconds;
        }
        catch (OperationCanceledException)
        {
            probe.Cancel();
            throw;
        }
        finally { probe.Exit(); }
    }
}

public sealed class FirstBehavior : IPipelineBehavior<Create, Answer>
{
    public async Task<Answer> HandleAsync(Create request, RequestHandlerDelegate<Answer> next, CancellationToken cancellationToken)
    {
        var result = await next(cancellationToken);
        return result with { Value = "first(" + result.Value + ")" };
    }
}

public sealed class SecondBehavior : IPipelineBehavior<Create, Answer>
{
    public async Task<Answer> HandleAsync(Create request, RequestHandlerDelegate<Answer> next, CancellationToken cancellationToken)
    {
        var result = await next(cancellationToken);
        return result with { Value = "second(" + result.Value + ")" };
    }
}

internal static class Registrations
{
    internal static void Handlers(IServiceCollection services, string prefix)
    {
        services.AddScoped<ScopedMarker>();
        services.AddSingleton<Probe>();
        services.AddCommand<Create, Answer, CreateHandler>(prefix + ".create");
        services.AddQuery<Read, Answer, ReadHandler>(prefix + ".read");
        services.AddQuery<Empty, string?, EmptyHandler>(prefix + ".empty");
        services.AddCommand<Complete, Unit, CompleteHandler>(prefix + ".complete");
        services.AddQuery<Slow, int, SlowHandler>(prefix + ".slow");
        services.AddQuery<Nested, string, NestedHandler>(prefix + ".nested");
        services.AddQuery<Large, string, LargeHandler>(prefix + ".large");
        services.AddCommand<Fail, Unit, FailHandler>(prefix + ".fail");
        services.AddScoped<IPipelineBehavior<Create, Answer>, FirstBehavior>();
        services.AddScoped<IPipelineBehavior<Create, Answer>, SecondBehavior>();
    }

    internal static void Client(IServiceCollection services, string prefix)
    {
        services.AddCommand<Create, Answer>(prefix + ".create");
        services.AddQuery<Read, Answer>(prefix + ".read");
        services.AddQuery<Empty, string?>(prefix + ".empty");
        services.AddCommand<Complete, Unit>(prefix + ".complete");
        services.AddQuery<Slow, int>(prefix + ".slow");
        services.AddQuery<Nested, string>(prefix + ".nested");
        services.AddQuery<Large, string>(prefix + ".large");
        services.AddCommand<Fail, Unit>(prefix + ".fail");
        services.AddQuery<Unhandled, int>(prefix + ".unhandled");
    }
}
