namespace In.Cqrs;

public interface IRequestTransport
{
    Task<object?> DispatchAsync(RequestRegistration registration, object request, CancellationToken cancellationToken);
}

internal sealed class RequestDispatcher(RequestRegistry registry, IRequestTransport transport) : IRequestDispatcher
{
    public Task<TResponse> SendAsync<TResponse>(ICommand<TResponse> command, CancellationToken cancellationToken = default) =>
        DispatchAsync(command, cancellationToken);

    public Task<TResponse> AskAsync<TResponse>(IQuery<TResponse> query, CancellationToken cancellationToken = default) =>
        DispatchAsync(query, cancellationToken);

    private async Task<TResponse> DispatchAsync<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        var registration = registry.Get(request.GetType());
        if (registration.ResponseType != typeof(TResponse))
            throw new InvalidOperationException($"Invalid response type for {registration.RequestType.Name}");

        return (TResponse)(await transport.DispatchAsync(registration, request, cancellationToken).ConfigureAwait(false))!;
    }
}
