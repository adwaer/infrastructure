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
for configuring the same `IQueryBuilder` in both transports.

## Release (manual)

Releases are published through the existing [AppVeyor project](https://ci.appveyor.com/).
Start the release build manually in AppVeyor after pushing the release commit.
Use a new major package version (2.0.0 for the CQRS breaking changes) and keep
all package versions consistent. The build should restore, build, test (with
NATS available), pack and publish `Infrastructure.sln`.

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
Use for api helpers and errors wrapper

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
  Adds:
  - IUserContextService:  uses in controller for getting user data

  Middleware method: **UseErrorsMiddleware**
  - Unhandled exceptions wrapper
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
