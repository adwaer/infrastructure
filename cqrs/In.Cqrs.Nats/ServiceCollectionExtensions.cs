using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using NATS.Client.Core;

namespace In.Cqrs.Nats;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddNatsCqrs(this IServiceCollection services, NatsCqrsOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        services.AddCqrsTransport<NatsTransport>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(options);
        services.TryAddSingleton<NatsRequestAdmission>();
        services.AddSingleton(_ => new NatsConnection(NatsOpts.Default with
        {
            Url = options.Url,
            RequestTimeout = options.RequestTimeout
        }));
        return services;
    }

    public static IServiceCollection AddNatsCqrsResponders(this IServiceCollection services) =>
        services.AddHostedService<NatsResponder>();
}
