using System;
using System.Reflection;
using AutoMapper;
using In.DataMapping.Automapper.Metadata;
using In.DataMapping.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace In.DataMapping.Automapper.Config
{
    public static class IocConfig
    {
        public static IServiceCollection AddMappingServices(this IServiceCollection services, params Assembly[] assemblies) =>
            services.AddMappingServices(_ => { }, assemblies);

        public static IServiceCollection AddMappingServices(this IServiceCollection services,
            Action<IMapperConfigurationExpression> configure, params Assembly[] assemblies)
        {
            ArgumentNullException.ThrowIfNull(configure);
            services.AddLogging();
            services.TryAddEnumerable(ServiceDescriptor.Singleton<IProjectionMetadataProvider, AutoMapperProjectionMetadataProvider>());

            services.TryAddSingleton<IQueryProjectionProvider, AutoMapperQueryProjectionProvider>();
            services.TryAddTransient<IMapperService, DefaultMapperService>();
            return services.AddAutoMapper(configure, assemblies);
        }
    }
}
