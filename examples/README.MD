# Examples

The current CQRS sample is in [cqrs/](cqrs/). The two web hosts use the same domain,
command/query handlers, EF Core persistence, domain event handlers and HTTP
controller. `Cqrs.Simple` uses the in-process dispatcher. `Cqrs.Nats` uses NATS
request/reply and can run as `Combined`, `Api` or `Worker`.

The `identity/` sample is historical and uses earlier published packages.

## Run locally

From the repository root:

```sh
dotnet run --project examples/cqrs/Cqrs.Simple
```

Start a NATS broker (`nats-server -a 127.0.0.1 -p 4222`), then start the NATS
example in another terminal. Its default role is `Combined` (HTTP + responder).

```sh
dotnet run --project examples/cqrs/Cqrs.Nats
```

To demonstrate two separate processes, use the same NATS broker and run:

```sh
dotnet run --project examples/cqrs/Cqrs.Nats -- --Nats:Role=Worker --urls=http://127.0.0.1:5003
dotnet run --project examples/cqrs/Cqrs.Nats -- --Nats:Role=Api --urls=http://127.0.0.1:5002
```

Use HTTP port 5000 for Simple and 5002 for NATS:

```sh
curl http://127.0.0.1:5000/user/1/balance
curl -X POST -d 'amount=125.50' http://127.0.0.1:5000/user/1/balance
curl http://127.0.0.1:5000/user/1/balance
```

Both hosts default to an isolated in-memory EF Core database. To persist data,
set `ConnectionStrings__DefaultConnection` for the process owning the handlers
and initialize the PostgreSQL database once with `--migrate-db`. The API-only
NATS process does not open a database connection. Set `Nats__Url` to use a
non-default broker.

## Generic queries

Inject `In.DataAccess.Queries.IQueryBuilder` once per consumer. The facade
resolves a fresh entity-specific query builder on every `ForGeneric<TEntity>()`
call. Registration is provided by `AddEfCoreServices<TContext>()` together with
the mapping services. For example:

```csharp
// IQueryBuilder queryBuilder, resolved from DI
var balance = await queryBuilder.ForGeneric<UserBalance>()
    .Where(UserBalanceSpecifications.ForUser(1))
    .FirstOrDefaultAsync();

var auditCount = await queryBuilder.ForGeneric<SimpleMessageResult>().CountAsync();
```

`GET /balances` is a working generic query example in both web applications:

```sh
curl 'http://127.0.0.1:5000/balances?page=1&pageSize=10&minBalance=50'
curl 'http://127.0.0.1:5002/balances?page=1&pageSize=10&minBalance=50'
```

The [shared query](cqrs/Cqrs.QueryHandlers/Features/Ordering/BalanceListReader.cs)
uses `Where`, `OrderBy`, `Select` and `PagedAsync` to return a page of DTOs with
`items`, `totalCount`, `page` and `pageSize`. Each operation resolves a fresh
builder since the builder modifies its query state during composition.

Both hosts use the same [BalancesController](cqrs/Web.Infrastructure/BalancesController.cs).
The controller depends on `IBalanceListReader`. The Simple host registers
`BalanceListReader`, which injects `IQueryBuilder` and executes the generic query
locally without registering a CQRS handler for the list. The NATS API registers
`NatsBalanceListReader`, which dispatches `ListBalancesQuery` containing pagination
and filter values. The worker's `ListBalancesHandler` calls the local
`BalanceListReader` against its database. LINQ expression trees, entity types and
query builders stay in the process that owns database access.

## Tests

```sh
# Simple HTTP flow only
dotnet test examples/cqrs/cqrs.sln -c Release --filter Category!=Integration

# Simple + NATS HTTP flows, with a broker running
NATS_TEST_URL=nats://127.0.0.1:4222 dotnet test examples/cqrs/cqrs.sln -c Release
```

The tests start actual Kestrel processes on dynamically assigned ports. The NATS
case starts a separate worker and API, checks that the worker has no public
balance endpoint, then runs the same HTTP assertions as Simple. Both verify
initial balance, credit/debit, isolation of two users, rejection of invalid
commands and generic query filtering, projection, sorting and pagination. Child processes are stopped after the test. The tests use a fresh
in-memory EF Core database per host.

## AppVeyor

Keep `Infrastructure.sln` as the build and packaging solution. The example
solution is separate, and all example projects set `IsPackable=false`.

On the existing Windows worker, select **Tests → Script** and **PowerShell**.
Use the following command:

```powershell
.\examples\cqrs\test-flows.ps1 -Configuration Release
```

The script starts a local broker, runs the library tests and both HTTP flow tests,
and shuts down the broker even if tests fail. It returns a nonzero exit code
if a test fails. The script does not publish packages.
