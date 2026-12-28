namespace In.Cqrs.Simple;

internal sealed class SimpleTransport(IServiceProvider scope) : IRequestTransport
{
    public Task<object?> DispatchAsync(RequestRegistration registration, object request, CancellationToken cancellationToken)
    {
        if (!registration.HasHandler)
            throw new InvalidOperationException($"No local handler for {registration.RequestType.Name}");

        return registration.ExecuteAsync(scope, request, cancellationToken);
    }
}
