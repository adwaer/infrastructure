namespace In.Cqrs;

public sealed class RequestRegistry
{
    private readonly Dictionary<Type, RequestRegistration> byType = new();

    public RequestRegistry(IEnumerable<RequestRegistration> registrations)
    {
        var subjects = new HashSet<string>(StringComparer.Ordinal);
        foreach (var registration in registrations)
        {
            if (!subjects.Add(registration.Subject))
                throw new InvalidOperationException($"Duplicate CQRS subject: {registration.Subject}");
            if (!byType.TryAdd(registration.RequestType, registration))
                throw new InvalidOperationException($"Duplicate CQRS request: {registration.RequestType.Name}");
        }
        Handlers = byType.Values.Where(x => x.HasHandler).ToArray();
    }

    public IReadOnlyList<RequestRegistration> Handlers { get; }

    public RequestRegistration Get(Type requestType) =>
        byType.TryGetValue(requestType, out var registration)
            ? registration
            : throw new InvalidOperationException($"Unregistered CQRS request: {requestType.Name}");
}
