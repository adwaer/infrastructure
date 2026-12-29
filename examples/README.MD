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

Open Swagger UI to execute the common API interactively:

- Simple: http://127.0.0.1:5000/swagger
- NATS (Combined or Api): http://127.0.0.1:5002/swagger

The NATS Worker role exposes only the health endpoint. The OpenAPI document
for each HTTP API is available at `/swagger/v1/swagger.json`.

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

Both hosts use the same [BalancesController](cqrs/Web.Infrastructure/BalancesController.cs).
It injects `IQueryBuilder` directly and uses `Where`, `OrderBy`, `Select` or
`ProjectTo` and `PagedAsync` to return a page of DTOs with `items`, `totalCount`,
`page` and `pageSize`. `/balances?mapped=true` demonstrates AutoMapper projection;
`/balances/summary` demonstrates count, sum, minimum, maximum and average.

The Simple host uses the local EF Core query builder. The NATS worker discovers its catalog from EF Core and AutoMapper in
[Program.cs](cqrs/Cqrs.Nats/Program.cs) and excludes the internal message audit entity.
The API has no EF Core model or mapping configuration; it retrieves and caches
the worker metadata over NATS.
There are no list-specific Reader implementations or CQRS handlers. Example
entity results are disabled for the remote catalog; use discovered projections
or aggregate results. The typed balance query continues to demonstrate a
traditional command/query handler. For the supported remote expressions and
registration API, see [remote generic queries](../cqrs/In.Cqrs.Nats.Queries/README.md).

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
commands and generic query filtering, projection, sorting, pagination and aggregates.
The additional integration test exercises multiple registered entities and DTOs
and rejects unregistered fields and entity results. Automatic-discovery tests
verify mapped DTOs, relationships, inheritance, worker-side exclusions (even with
a conflicting client catalog), and version refresh after worker configuration changes. Child processes are stopped
after the test. The tests use a fresh
in-memory EF Core database per host.

The transition tests use the same model and assertions for local and remote
queries, including mixed `OfType`/`SwitchEntity` chains, filtering, ordering,
projections, aggregates and pagination. They default to EF Core InMemory.
For a real PostgreSQL check, set `CQRS_TEST_POSTGRES_URL` to an Npgsql connection
string for a local test server whose user can create/drop databases. The tests
create and delete uniquely named databases; the database specified in the
connection string is not used for test data.

```sh
CQRS_TEST_POSTGRES_URL='Host=127.0.0.1;Port=5432;Username=postgres;Password=postgres' \
NATS_TEST_URL=nats://127.0.0.1:4222 \
dotnet test examples/cqrs/cqrs.sln -c Release --filter FullyQualifiedName~GenericQueryTransitionTests
```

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
