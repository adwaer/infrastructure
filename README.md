# Infrastructure

Shared .NET libraries for CQRS, DDD, data access, mapping, authentication,
logging and functional programming. Open `Infrastructure.sln` to build and
test the current libraries.

## CQRS

The unified async API consists of the core and transport projects under `cqrs/`,
plus an optional generic-query integration.

| Project | NuGet package | Purpose |
| --- | --- | --- |
| In.Cqrs | In.Infrastructure.Cqrs | Contracts, dispatcher, registry and pipeline |
| In.Cqrs.Simple | In.Infrastructure.Cqrs.Simple | In-process execution |
| In.Cqrs.Nats | In.Infrastructure.Cqrs.Nats | NATS request/reply with hosted responders |
| In.Cqrs.Nats.Queries | In.Infrastructure.Cqrs.Nats.Queries | Generic database queries over NATS |

The replacement API uses typed async commands and queries, scoped DI and
cancellation. Register handlers explicitly using stable subject names.

### In-process

```csharp
services.AddSimpleCqrs()
    .AddCommand<CreateOrder, Guid, CreateOrderHandler>("orders.create.v1")
    .AddQuery<GetOrder, Order, GetOrderHandler>("orders.get.v1");
```

### Distributed

```csharp
// Requesting application
services.AddNatsCqrs(new NatsCqrsOptions { Url = "nats://localhost:4222" })
    .AddCommand<CreateOrder, Guid>("orders.create.v1");

// Worker
services.AddNatsCqrs(new NatsCqrsOptions { Url = "nats://localhost:4222", QueueGroup = "orders" })
    .AddNatsCqrsResponders()
    .AddCommand<CreateOrder, Guid, CreateOrderHandler>("orders.create.v1");
```

See [CQRS documentation](cqrs/README.md) for dispatching, pipelines, cancellation,
timeout semantics and test commands. Generic database query contracts live in
`In.DataAccess.Queries`. See [remote generic queries](cqrs/In.Cqrs.Nats.Queries/README.md)
for configuring the same `IQueryBuilder` in both transports. The NATS worker can
automatically discover the catalog from DataAccess and DataMapping metadata providers;
the API synchronizes its cached copy over NATS.

## Release (manual)

Releases are built by the manual [Publish NuGet packages workflow](https://github.com/adwaer/infrastructure/actions/workflows/publish.yml).
All libraries share the default version in root `Directory.Build.props` (1.1.1).
The release includes breaking changes to the previous CQRS and data-access
contracts, so consumers must upgrade the related packages together.

1. Sign in to NuGet.org and open **Trusted Publishing** under your account.
   Create a policy with owner `Adwaer`, GitHub repository owner `adwaer`,
   repository `infrastructure`, workflow file `publish.yml`, and environment
   `nuget-release`. Allow creating packages and publishing new versions with
   package pattern `In.Infrastructure.*`. See the
   [trusted publishing documentation](https://learn.microsoft.com/en-us/nuget/nuget-org/trusted-publishing).
2. The GitHub environment `nuget-release` allows publishing from `master`.
   It contains the `NUGET_USER` secret (NuGet profile name, `Adwaer`). The
   publish job exchanges an OIDC token for an API key valid for one hour.
3. Open **Actions → Publish NuGet packages → Run workflow** on `master`.
4. Enter a new version, for example `1.1.1` or `1.1.2`. Leave **publish**
   unchecked to build, run integration tests and download the NuGet artifact.
5. Check **publish** when ready to release. The same verified package artifact
   is downloaded by the publish job; no rebuild is performed during publishing.

The build runs the library and example tests with real NATS, PostgreSQL and a
MongoDB replica set, then packages only `Infrastructure.sln`. Test results
and packages are available as workflow artifacts. Publishing is manual and
requires successful tests. Existing versions are skipped on retry.

AutoMapper 15 requires a license. Configure licensing for the consuming application
according to the [AutoMapper licensing documentation](https://docs.automapper.io/en/stable/License-configuration.html).

For local verification:

```sh
dotnet build Infrastructure.sln
dotnet test Infrastructure.sln --filter Category!=Integration
```

Start a separate local NATS broker to run the integration suite, as described
in the CQRS documentation.

# Other features

## In.Specifications

There are implemented specification pattern
Used for:
1. specification queries
2. repository specification query
3. GenericQueryBuilder (inject `IQueryBuilder` from `In.DataAccess.Queries` and call `ForGeneric<TEntity>()`; see the [generic query example](examples/README.MD#generic-queries))

## In.FunctionalCSharp

Use for functional code
I always use it for commands way

## In.Auth.Identity.Server

Use to make your own identity server

## In.Web

Register the request exception middleware before the endpoints it should protect.
The original parameterless call and the default `{"message":"..."}` JSON
envelope remain available.

```csharp
using In.Web.Config;
using In.Web.Middlerwares;

app.UseErrorsMiddleware(options =>
{
    options.MapException = (context, exception) => exception switch
    {
        InvalidOperationException => new ErrorResponse(409, new { code = "conflict" }),
        _ => new ErrorResponse(500, new { code = "internal_error", traceId = context.TraceIdentifier })
    };
});
```

`ErrorResponse` allows selecting the HTTP status, JSON payload and JSON media
type (for example `application/problem+json`). Set `options.SerializerOptions`
to customize JSON naming and converters. Use `ErrorResponse.FromException`
as the fallback for the built-in mapping. Existing client-exception status
mapping is preserved; `BadHttpRequestException` uses its own status code.
Unexpected server errors use a generic client message and are logged by the
middleware. Applications can explicitly choose their own mapping.

The middleware leaves request bodies available for downstream incremental reads
and endpoint-specific request limits. It writes an error response only before
the response starts and while the request remains connected. If an exception
occurs during streaming or after cancellation, the original exception propagates
to the hosting server so it can terminate the connection or response stream.
It does not append JSON to a partially transmitted response.

Tests use real Kestrel connections for streamed upload/download, response
failure after the first chunk and client disconnect:

```sh
dotnet test In.Web.Tests/In.Web.Tests.csproj -c Release
```

# Service configuration

Configurations:
1. In.Common:
  _ There are services and helpers _
 Ioc method: **AddCommonServices**

 Adds:
 - IDiScope:      service locator
 - ITypeFactory:  try to get Type be string
 Helpers:
 - AsyncHelpers:  runs task in the sync mode
 - IocExtensions: extensions for Ioc:
      RegisterAssemblyImplementationsScoped,
      RegisterAssemblyImplementationsSingleton,
      AddScopedGenerics`

2. In.Web:
  There are services and middleware
  Ioc method: **AddWebServices**
  Middleware method: **UseErrorsMiddleware**
  - Configurable JSON error responses and streaming-safe exception handling
3. In.Auth:
  There are configuration extensions:
    - AddAuth

3. In.Specifications
  There are Specification pattern and a helper:
  **Specifications** - Main functional class, have and/or/not implementations
  **Utility** - helpers

4. In.Logging
  There are services for logging
  Ioc method: **AddLoggerServices**
  Add:
    - ILogService: logging methods

5. In.FunctionalCSharp
  There are Functional extensions for business logic
  **Result** - Main functional class

6. In.DDD (**Not ready yet!**)
  There are domain UOW / Repo / Dispatcher / Event Handlers
  Ioc method: DddModuleBuilder.AddServices
  We recommend you to use it only on "Commands Way" because of performance

7. In.DataMapping
  There are IMapperService abstraction only
  **Implementations libs**:
    - In.DataMapping.Automapper

8. In.DataAccess
  There are abstractions for Domain like IHasKey
  Repositury abstractions:
    - IDatasetUow
    - ILinqProvider
    - IRepository

  **Implementations libs**:
    - In.DataAccess.EfCore
    - In.DataAccess.Mongo

9. In.Cqrs
    - `ICommand<T>`, `IQuery<T>`, async handlers and `IRequestDispatcher`
    - `IPipelineBehavior<TRequest, TResponse>` for opt-in execution policies
    - In.Cqrs.Simple and In.Cqrs.Nats transport adapters

10. In.Auth.Identity.Server
	There are Configuration and services for indetity server
	Abstractions:
		- ISigninService
		- ITokenService

	AuthException - custom exceptions from services


## Settings summary

See [ProjectBuilder.cs](docs/ProjectBuilder.cs) for optional module registration
helpers. The source-based CQRS example is in [examples/cqrs](examples/cqrs).
The older package-based example in `examples/identity`
remains pinned to its historical NuGet release.

### Data access changes

Generic query terminals, repository reads, and asynchronous commits accept an
optional cancellation token. Custom implementations of those interfaces must
update their signatures. Register mappings through `AddMappingServices`, which
registers the projection abstraction shared by EF Core and MongoDB. The
configuration overload accepts an AutoMapper configuration action, including
license settings for production deployments. Each scope
uses one unit of work. EF Core greedy loading follows model metadata, stops
cycles, and defaults to a maximum navigation depth of eight.

MongoDB uses the native LINQ provider and stages writes until commit. Both
`CommitAsync` and the explicitly synchronous `Commit` execute staged writes in
a MongoDB transaction (requires a replica set or sharded cluster). Existing
collections created by earlier versions under the literal names `T` and
`TEntity` need migration into the collections named after their entity types
before upgrading. Read operations access persisted data; uncommitted writes are
held by the scoped unit of work.

To include the MongoDB integration test, supply
`CQRS_TEST_MONGO_URL` pointing to a test replica set in addition to the NATS and
PostgreSQL test configuration described in the examples.
