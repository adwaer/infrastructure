using Microsoft.Extensions.DependencyInjection;

namespace In.Cqrs.Simple;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddSimpleCqrs(this IServiceCollection services) =>
        services.AddCqrsTransport<SimpleTransport>();
}
