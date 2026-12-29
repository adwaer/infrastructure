using System.Collections.Concurrent;

namespace In.Cqrs.Nats;

/// <summary>Bounds published requests per subject without blocking waiting threads.</summary>
internal sealed class NatsRequestAdmission(NatsCqrsOptions options) : IDisposable
{
    private readonly ConcurrentDictionary<string, SemaphoreSlim> subjects = new(StringComparer.Ordinal);

    internal async Task<SemaphoreSlim> EnterAsync(string subject, CancellationToken cancellationToken)
    {
        var gate = subjects.GetOrAdd(subject, _ => new SemaphoreSlim(options.MaxInFlightPerSubject, options.MaxInFlightPerSubject));
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        return gate;
    }

    public void Dispose()
    {
        foreach (var gate in subjects.Values) gate.Dispose();
    }
}
