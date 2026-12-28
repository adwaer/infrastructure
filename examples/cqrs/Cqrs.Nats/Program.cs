using Cqrs.Domain.Features.Ordering;
using Cqrs.Domain.Features.Ordering.Criteria;
using Cqrs.Domain.Features.Ordering.QueryResult;
using Cqrs.QueryHandlers.Features.Ordering;
using Cqrs.Nats;
using In.Cqrs;
using In.Cqrs.Nats;
using Web.Infrastructure;

var migrate = args.Contains("--migrate-db");
var builder = WebApplication.CreateBuilder(args.Where(arg => arg != "--migrate-db").ToArray());
var role = builder.Configuration["Nats:Role"] ?? "Combined";
if (role is not ("Combined" or "Api" or "Worker"))
    throw new InvalidOperationException("Nats:Role must be Combined, Api or Worker");

builder.Services.AddNatsCqrs(new NatsCqrsOptions
{
    Url = builder.Configuration["Nats:Url"] ?? "nats://127.0.0.1:4222",
    QueueGroup = "balance-example",
    MaxConcurrencyPerSubject = 1
});
if (role is "Combined" or "Worker")
    builder.Services.AddBalanceHandlers(builder.Configuration)
        .AddQuery<ListBalancesQuery, BalancePage, ListBalancesHandler>(BalanceSubjects.List)
        .AddNatsCqrsResponders();
else
    builder.Services.AddBalanceContracts()
        .AddQuery<ListBalancesQuery, BalancePage>(BalanceSubjects.List);

if (role is not "Worker")
{
    builder.Services.AddScoped<IBalanceListReader, NatsBalanceListReader>();
    builder.Services.AddBalanceHttp();
}
builder.Services.AddHealthChecks();
var app = builder.Build();
if (migrate)
{
    await app.MigrateBalanceDatabaseAsync();
    return;
}
app.MapBalanceHttp(role is not "Worker");
await app.RunAsync();
