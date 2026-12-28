# Generic queries over NATS

`In.Infrastructure.Cqrs.Nats.Queries` is an optional integration between
`In.DataAccess.Queries.IQueryBuilder` and the NATS CQRS transport. It keeps the
core CQRS packages independent of data access. Both the local and remote
implementations expose `ForGeneric<TEntity>()`.

Register the same catalog (stable entity and projection aliases) in both
processes. Explicitly list the scalar fields that may be read by a query.
`allowEntityResults` opts into returning complete entities. Prefer registered
DTOs for application APIs.

```csharp
var catalog = new GenericQueryCatalog(maxPageSize: 1000)
    .AddEntity<UserBalance>("user-balance", false,
        nameof(UserBalance.UserId), nameof(UserBalance.Balance))
    .AddProjection<UserBalance, BalanceItem>("balance-item");

// API, after AddNatsCqrs(...)
services.AddNatsGenericQueries(catalog);

// Worker, after AddNatsCqrs(...), AddEfCoreServices<TContext>(...),
// AddMappingServices(...) and registration of the DbContext
services.AddNatsGenericQueries(catalog, respond: true, useRemoteBuilder: false)
    .AddNatsCqrsResponders();
```

For a combined API/worker host, set `respond: true` and leave
`useRemoteBuilder: true` so the API uses NATS. The generic responder resolves the
local, entity-specific `IGenericQueryBuilder<TEntity>` rather than the remote
facade, including in combined mode. The optional `subject` parameter identifies
an independent application catalog on a shared broker. Use the same subject on
both peers and matching permissions, aliases and fields.

```csharp
var page = await queryBuilder.ForGeneric<UserBalance>()
    .Where(UserBalanceSpecifications.AtLeast(50))
    .OrderBy(x => x.Balance, descending: true)
    .ThenBy(x => x.UserId)
    .Select(x => new BalanceItem(x.UserId, x.Balance))
    .PagedAsync(1, 20);

var sum = await queryBuilder.ForGeneric<UserBalance>()
    .Select(x => x.Balance)
    .SumAsync(x => x);
```

A single registered CQRS request/reply handler receives a structured description
of the query. The worker builds the LINQ expressions against its local model and
executes using the existing query builder and database provider. The response
contains JSON values and the total item count for paginated requests. The client
reconstructs `IPagedList<T>` locally. There is no per-query handler or Reader
registration.

## Supported operations

- `Where`: scalar field comparisons, equality, captured scalar values, null,
  boolean expressions, arithmetic, conversions, coalescing and string
  `Contains`, `StartsWith`, `EndsWith` with one string argument. Scalar collection
  membership (`Enumerable.Contains` or `List<T>.Contains`) accepts captured or
  literal arrays (up to 1000 values). Nullable `Value`/`HasValue` and string
  `Length` are supported.
- `OrderBy` and `ThenBy`, ascending or descending.
- `Select`: scalar results and explicitly registered DTO constructor/property
  projections. `ProjectTo<T>` uses the worker's AutoMapper configuration for
  a registered DTO.
- `FirstOrDefaultAsync`, `AllAsync`, `PagedAsync`, `CountAsync`, `SumAsync`,
  `AverageAsync`, `MinAsync` and `MaxAsync`. Use scalar projections for min/max.
  Empty-sequence aggregate semantics depend on the local database provider.
- Each `ForGeneric<TEntity>()` starts an independent query. `Select` and
  `ProjectTo` snapshot the composed operations.

The wire format uses registered aliases and allowlisted fields and operators;
workers never resolve arbitrary CLR type names or execute incoming code.
Anonymous DTOs, arbitrary method calls, navigation traversal (`SwitchEntity`),
polymorphic switching (`OfType`), and other unsupported expression nodes are
rejected by the remote implementation. The local builder still supports its
existing LINQ functionality. Both applications should use the documented
portable subset when the transport can be switched. Page size is configurable
(default 1000); per-message filter/order and expression-depth limits protect the
worker from excessively complex shapes. `AllAsync` is unrestricted, so prefer
pagination for potentially large collections. Entity/field registration restricts
query shape and is not an authorization policy: use broker permissions and
application data-access restrictions appropriate to the service. Existing
NATS request deadlines apply; the current generic builder terminal methods
have no cancellation-token parameter for cancelling database execution.
