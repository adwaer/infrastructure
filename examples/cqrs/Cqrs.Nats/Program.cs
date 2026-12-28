using Cqrs.Domain.Features.Ordering.Models;
using Cqrs.Domain.Models;
using Cqrs.Domain.Features.Ordering.QueryResult;
using In.Cqrs.Nats;
using In.Cqrs.Nats.Queries;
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
var respond = role is "Combined" or "Worker";
if (respond)
    builder.Services.AddBalanceHandlers(builder.Configuration).AddNatsCqrsResponders();
else
    builder.Services.AddBalanceContracts();

var catalog = new GenericQueryCatalog()
    .AddEntity<UserBalance>("user-balance", false, nameof(UserBalance.UserId), nameof(UserBalance.Balance))
    .AddProjection<UserBalance, BalanceItem>("balance-item")
    .AddEntity<SimpleMessageResult>("message-result", false, nameof(SimpleMessageResult.Id));
builder.Services.AddNatsGenericQueries(catalog, respond, useRemoteBuilder: role is not "Worker");
if (role is not "Worker") builder.Services.AddBalanceHttp();
builder.Services.AddHealthChecks();
var app = builder.Build();
if (migrate)
{
    await app.MigrateBalanceDatabaseAsync();
    return;
}
app.MapBalanceHttp(role is not "Worker");
await app.RunAsync();
