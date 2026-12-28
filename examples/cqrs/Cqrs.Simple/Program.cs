using In.Cqrs.Simple;
using Web.Infrastructure;

var migrate = args.Contains("--migrate-db");
var builder = WebApplication.CreateBuilder(args.Where(arg => arg != "--migrate-db").ToArray());
builder.Services.AddSimpleCqrs().AddBalanceHandlers(builder.Configuration).AddBalanceHttp();
builder.Services.AddHealthChecks();
var app = builder.Build();
if (migrate)
{
    await app.MigrateBalanceDatabaseAsync();
    return;
}
app.MapBalanceHttp();
await app.RunAsync();
