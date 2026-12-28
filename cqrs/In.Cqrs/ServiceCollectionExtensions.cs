using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace In.Cqrs;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddCqrs(this IServiceCollection services)
    {
        services.TryAddSingleton<RequestRegistry>();
        services.TryAddScoped<IRequestDispatcher, RequestDispatcher>();
        return services;
    }

    public static IServiceCollection AddCommand<TCommand, TResponse, THandler>(this IServiceCollection services, string subject)
        where TCommand : ICommand<TResponse>
        where THandler : class, ICommandHandler<TCommand, TResponse> =>
        RegisterHandler<TCommand, TResponse, THandler>(services, subject);

    public static IServiceCollection AddQuery<TQuery, TResponse, THandler>(this IServiceCollection services, string subject)
        where TQuery : IQuery<TResponse>
        where THandler : class, IQueryHandler<TQuery, TResponse> =>
        RegisterHandler<TQuery, TResponse, THandler>(services, subject);

    public static IServiceCollection AddCommand<TCommand, TResponse>(this IServiceCollection services, string subject)
        where TCommand : ICommand<TResponse> =>
        Register<TCommand, TResponse>(services, subject, false);

    public static IServiceCollection AddQuery<TQuery, TResponse>(this IServiceCollection services, string subject)
        where TQuery : IQuery<TResponse> =>
        Register<TQuery, TResponse>(services, subject, false);

    public static IServiceCollection AddCqrsTransport<TTransport>(this IServiceCollection services)
        where TTransport : class, IRequestTransport
    {
        if (services.Any(descriptor => descriptor.ServiceType == typeof(IRequestTransport)))
            throw new InvalidOperationException("A CQRS transport is already registered");
        services.AddCqrs();
        return services.AddScoped<IRequestTransport, TTransport>();
    }

    private static IServiceCollection RegisterHandler<TRequest, TResponse, THandler>(IServiceCollection services, string subject)
        where TRequest : IRequest<TResponse>
        where THandler : class, IRequestHandler<TRequest, TResponse>
    {
        Register<TRequest, TResponse>(services, subject, true);
        return services.AddScoped<IRequestHandler<TRequest, TResponse>, THandler>();
    }

    private static IServiceCollection Register<TRequest, TResponse>(IServiceCollection services, string subject, bool hasHandler)
        where TRequest : IRequest<TResponse>
    {
        // Only concrete, literal NATS subjects are accepted; the local transport uses the same identities.
        if (string.IsNullOrWhiteSpace(subject) || subject.Split('.').Any(token =>
            token.Length == 0 || token.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || c is '*' or '>')))
            throw new ArgumentException("A concrete request subject is required", nameof(subject));

        services.AddCqrs();
        return services.AddSingleton<RequestRegistration>(new RequestRegistration<TRequest, TResponse>(subject, hasHandler));
    }
}
