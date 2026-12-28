using Microsoft.Extensions.DependencyInjection;

namespace In.Cqrs;

/// <summary>A registered request and its stable transport address. No incoming type names are resolved.</summary>
public abstract class RequestRegistration(Type requestType, Type responseType, string subject, bool hasHandler)
{
    public Type RequestType { get; } = requestType;
    public Type ResponseType { get; } = responseType;
    public string Subject { get; } = subject;
    public bool HasHandler { get; } = hasHandler;

    public abstract Task<object?> ExecuteAsync(IServiceProvider scope, object request, CancellationToken cancellationToken);
}

internal sealed class RequestRegistration<TRequest, TResponse>(string subject, bool hasHandler)
    : RequestRegistration(typeof(TRequest), typeof(TResponse), subject, hasHandler)
    where TRequest : IRequest<TResponse>
{
    public override async Task<object?> ExecuteAsync(IServiceProvider scope, object request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var typedRequest = (TRequest)request;
        RequestHandlerDelegate<TResponse> next = ct =>
        {
            ct.ThrowIfCancellationRequested();
            return scope.GetRequiredService<IRequestHandler<TRequest, TResponse>>().HandleAsync(typedRequest, ct);
        };

        // Registration order defines the outer-to-inner pipeline order.
        foreach (var behavior in scope.GetServices<IPipelineBehavior<TRequest, TResponse>>().Reverse())
        {
            var inner = next;
            next = ct => behavior.HandleAsync(typedRequest, inner, ct);
        }

        return await next(cancellationToken).ConfigureAwait(false);
    }
}
