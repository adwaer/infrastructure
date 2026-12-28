using Cqrs.QueryHandlers.Features.Ordering;
using In.Cqrs.Simple;
using Web.Infrastructure;

var migrate = args.Contains("--migrate-db");
var builder = WebApplication.CreateBuilder(args.Where(arg => arg != "--migrate-db").ToArray());
builder.Services.AddSimpleCqrs().AddBalanceHandlers(builder.Configuration).AddBalanceHttp();
builder.Services.AddScoped<IBalanceListReader>(services => services.GetRequiredService<BalanceListReader>());
builder.Services.AddHealthChecks();
var app = builder.Build();
if (migrate)
{
    await app.MigrateBalanceDatabaseAsync();
    return;
}
app.MapBalanceHttp();
await app.RunAsync();
