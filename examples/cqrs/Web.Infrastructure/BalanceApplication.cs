using Cqrs.CommandHandlers.Features.Ordering;
using Cqrs.Domain.Features.Ordering;
using Cqrs.Domain.Features.Ordering.Commands;
using Cqrs.Domain.Features.Ordering.Criteria;
using Cqrs.Domain.Features.Ordering.QueryResult;
using Cqrs.EventHandlers.Features.Ordering;
using Cqrs.QueryHandlers.Features.Ordering;
using Ef.Dal;
using In.Cqrs;
using In.Common.Config;
using In.DataAccess.EfCore.Config;
using In.DataMapping.Automapper.Config;
using In.DDD.Config;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi.Models;

namespace Web.Infrastructure;

public static class BalanceApplication
{
    public static IServiceCollection AddBalanceHandlers(this IServiceCollection services, IConfiguration config)
    {
        var connection = config.GetConnectionString("DefaultConnection");
        services.AddDbContext<EfCtx>(options =>
        {
            if (string.IsNullOrWhiteSpace(connection))
                options.UseInMemoryDatabase("balance-example");
            else
                options.UseNpgsql(connection);
        });
        services.AddCommonServices();
        services.AddEfCoreServices<EfCtx>(typeof(EfCtx).Assembly);
        services.AddDddServices(typeof(WriteConsoleAfterUserChangeEventHandler).Assembly);
        services.AddMappingServices(typeof(BalanceMappingProfile).Assembly);
        return services
            .AddCommand<ChangeBalanceCmd, ChangeBalanceResult, ChangeBalanceHandler>(BalanceSubjects.Change)
            .AddQuery<UserBalanceCriterion, UserBalanceQueryResult, UserBalanceQueryHandler>(BalanceSubjects.Get);
    }

    public static IServiceCollection AddBalanceContracts(this IServiceCollection services) => services
        .AddCommand<ChangeBalanceCmd, ChangeBalanceResult>(BalanceSubjects.Change)
        .AddQuery<UserBalanceCriterion, UserBalanceQueryResult>(BalanceSubjects.Get);

    public static IServiceCollection AddBalanceHttp(this IServiceCollection services)
    {
        services.AddControllers().AddApplicationPart(typeof(UserBalanceController).Assembly);
        services.AddSwaggerGen(options => options.SwaggerDoc("v1", new OpenApiInfo
        {
            Title = "CQRS Balance API",
            Version = "v1"
        }));
        return services;
    }

    public static async Task MigrateBalanceDatabaseAsync(this WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<EfCtx>().Database;
        if (database.IsRelational()) await database.MigrateAsync();
        else await database.EnsureCreatedAsync();
    }

    public static void MapBalanceHttp(this WebApplication app, bool exposeApi = true)
    {
        app.MapHealthChecks("/", new HealthCheckOptions
        {
            ResponseWriter = (context, _) => context.Response.WriteAsJsonAsync("The service is online")
        });
        if (exposeApi)
        {
            app.UseSwagger();
            app.UseSwaggerUI(options => options.SwaggerEndpoint("v1/swagger.json", "CQRS Balance API v1"));
            app.MapControllers();
        }
    }
}
