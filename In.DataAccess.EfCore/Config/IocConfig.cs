using System.Reflection;
using In.Common;
using In.DataAccess.EfCore.Implementations;
using In.DataAccess.EfCore.Metadata;
using In.DataAccess.Metadata;
using In.DataAccess.Queries;
using In.DataAccess.Repository;
using In.DataAccess.Repository.Abstract;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace In.DataAccess.EfCore.Config
{
    public static class IocConfig
    {
        /// <summary>
        /// Dont forget init db provider!!!
        /// </summary>
        /// <param name="services"></param>
        /// <param name="assemblies"></param>
        /// <typeparam name="TCtx"></typeparam>
        /// <returns></returns>
        public static IServiceCollection AddEfCoreServices<TCtx>(this IServiceCollection services,
            params Assembly[] assemblies) where TCtx: DbContext
        {
            services.TryAddScoped<IQueryBuilder, QueryBuilder>();
            services.TryAddScoped<IEntityMetadataProvider, EfEntityMetadataProvider>();

            return services
                .AddScoped<DbContext>(services => services.GetRequiredService<TCtx>())
                .AddScoped<IDataSetUow, EfDatasetUow>()
                .AddTransient<ISimpleQueryProvider, EfSimpleQueryProvider>()
                .AddTransient<IGreedyQueryProvider, EfGreedyQueryProvider>()
                .AddTransient(typeof(IRepository<>), typeof(SimpleRepository<>))
                .RegisterAssemblyImplementationsTransient(typeof(IRepository<>), assemblies)
                .AddTransient(typeof(IGenericQueryBuilder<>), typeof(GenericQueryBuilder<>))
                .Scan(scan => scan
                    .FromAssemblies(assemblies)
                    .AddClasses(classes => classes.AssignableTo(typeof(GenericQueryBuilder<>)))
                    .AsImplementedInterfaces()
                    .WithTransientLifetime()
                );
        }
    }
}