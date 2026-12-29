# Generic queries over NATS

`In.Infrastructure.Cqrs.Nats.Queries` is an optional integration between
`In.DataAccess.Queries.IQueryBuilder` and the NATS CQRS transport. It keeps the
core CQRS packages independent of data access. Both the local and remote
implementations expose `ForGeneric<TEntity>()`.

## Automatic catalog (recommended)

`In.DataAccess` defines `IEntityMetadataProvider`. `In.DataAccess.EfCore`
registers its implementation with `AddEfCoreServices<TContext>()` and discovers
queryable model entities implementing `IHasKey`, mapped public scalar properties,
inheritance and reference navigations. Keyless, owned and shared-CLR EF types
are excluded from discovery. Unsupported scalar types and collection navigations
are outside the portable generic-query contract.

`In.DataMapping` defines `IProjectionMetadataProvider`.
`In.DataMapping.Automapper` registers its implementation with
`AddMappingServices(...)`. It inspects the queryable `ProjectTo` expression from
each configured type map and discovers the scalar source paths and reference
navigation null checks. Runtime-only maps, unsupported nested collection
projections and maps with indeterminate dependencies are omitted. A map is
exposed only if its source dependencies are all exposed by the worker catalog.

Configure the worker once:

```csharp
services.AddEfCoreServices<MyDbContext>(typeof(MyDbContext).Assembly);
services.AddMappingServices(typeof(MyMappingProfile).Assembly);
services.AddNatsCqrs(natsOptions)
    .AddNatsGenericQueries(options => options
        .ExcludeEntity<InternalAudit>()
        .ExcludeProperty<User>(user => user.PasswordHash)
        .ExcludeNavigation<User>(user => user.PrivateProfile)
        .ExcludeProjection<User, PrivateUserDto>(),
        respond: true, useRemoteBuilder: false)
    .AddNatsCqrsResponders();
```

For the API, the shared entity and DTO CLR definitions are sufficient. It
needs neither EF Core nor AutoMapper configuration:

```csharp
services.AddNatsCqrs(natsOptions)
    .AddNatsGenericQueries();
```

For a combined host, set `respond: true, useRemoteBuilder: true`. Reference
navigation paths can be composed from registered EF relationships, including
paths through several entities. `OfType` is inferred from the registered CLR
inheritance hierarchy. Stable aliases use assembly simple names and CLR type
names; the worker resolves only its local types, never remote type names.

The worker builds a snapshot through metadata providers at host startup and serves it on
`cqrs.generic-query.v2.catalog` (or the configured subject plus `.catalog`).
It contains available entities, field names/types, projection result schemas, relationships,
subtypes and page limits. A deterministic hash identifies the snapshot version.
The API fetches it asynchronously before the first terminal query operation,
shares the cached snapshot across request scopes and includes its version in
requests. If a worker rejects an old version before executing the query, the
API refreshes and retries once. A cached validation miss also triggers a
refresh once. Expiry defaults to five minutes and can be set using
`CatalogCacheDuration`; page limits use `MaxPageSize`. Deploy workers sharing a
queue group with the same catalog and access policy. Worker restart rebuilds
the metadata snapshot.

The worker revalidates the complete query regardless of the API catalog. Entity,
property, navigation and projection exclusions are enforced on the worker;
base-type property and navigation exclusions also apply to derived catalog
entries. Auto-discovery exposes the eligible model by default, so configure
exclusions appropriate to the service. Excluding a CLR type removes it as a
query source and transition target; it does not implement row-level data access
rules for queries against an allowed base entity. Apply application authorization
and database query filters separately. Automatic catalogs default to registered
DTO/scalar projections and aggregates, with raw entity results disabled. Use
`AllowEntityResults<TEntity>()` to opt in for an entity whose public properties
are all exposed mapped scalars and which has no model-derived types.

## Explicit catalog

The explicit registration API remains available for custom aliases, selected
entity exposure, non-EF providers or projections not derived from AutoMapper.
Register the same explicit catalog on both peers. This mode does not require
catalog discovery or synchronization.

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
of the query. The worker replays an ordered plan of operations against its local model using
the existing query builder and database provider. Only the initial query starts
from a database set; type transitions compose the existing query. The response
contains JSON values and the total item count for paginated requests. The client
reconstructs `IPagedList<T>` locally. There is no per-query handler or Reader
registration.

## Related and derived entities

Register each entity that may be used as a source or transition target. For
`SwitchEntity`, also register the navigation path on the source type. The path
can contain several readable public reference properties. `OfType` requires
only that both types are registered and the target is assignable to the current
entity. For example, with a registered base/derived model:

```csharp
var catalog = new GenericQueryCatalog()
    .AddEntity<Entry>("entry", false, nameof(Entry.Id), nameof(Entry.Credit))
    .AddEntity<Payment>("payment", false, nameof(Payment.Id), nameof(Payment.Fee))
    .AddEntity<Account>("account", false, nameof(Account.Id), nameof(Account.Balance))
    .AddNavigation<Payment, Account>(payment => payment.Account);

var amounts = await queryBuilder.ForGeneric<Entry>()
    .OfType<Payment>()
    .SwitchEntity(payment => payment.Account)
    .OrderBy(account => account.Id)
    .Select(account => account.Balance)
    .AllAsync();
```

The transition uses the registered expression on the worker. It never starts a
new query against the target entity set. Source filtering, multiplicity and
ordering are preserved according to the local database provider. Register
navigation paths for the actual source type, including derived source types.
Raw entity result permission and projection registrations apply to the final
entity after all transitions.

The ordered plan uses `cqrs.generic-query.v2` by default. Upgrade both API and
worker together; the v1 filters/orders message is a different wire contract.
Existing custom subject configurations must also use matching protocol versions.

## Supported operations

- `Where`: scalar field comparisons, equality, captured scalar values, null,
  boolean expressions, arithmetic, conversions, coalescing and string
  `Contains`, `StartsWith`, `EndsWith` with one string argument. Scalar collection
  membership (`Enumerable.Contains` or `List<T>.Contains`) accepts captured or
  literal arrays (up to 1000 values). Nullable `Value`/`HasValue` and string
  `Length` are supported.
- `OrderBy` and `ThenBy`, ascending or descending.
- `SwitchEntity`: explicitly registered reference navigation/property paths.
- `OfType<TDerived>`: narrow the query to a registered assignable derived type.
  Filter, order and projection operations before and after type transitions apply
  to their respective entities.
- `Select`: scalar results and explicitly registered DTO constructor/property
  projections. `ProjectTo<T>` uses the worker's AutoMapper configuration for
  a registered DTO.
- `FirstOrDefaultAsync`, `AllAsync`, `PagedAsync`, `CountAsync`, `SumAsync`,
  `AverageAsync`, `MinAsync` and `MaxAsync`. Use scalar projections for min/max.
  Empty-sequence aggregate semantics depend on the local database provider.
- Each `ForGeneric<TEntity>()` starts an independent query. `Select` and
  `ProjectTo` snapshot the composed operations.

The wire format uses registered aliases, field types and allowlisted fields and operators;
workers never resolve arbitrary CLR type names or execute incoming code.
Anonymous DTOs, arbitrary method calls, unregistered navigation paths and other
unsupported expression nodes are rejected by the remote implementation. The local builder still supports its
existing LINQ functionality. Both applications should use the documented
portable subset when the transport can be switched. Page size is configurable
(default 1000); per-message filter/order and expression-depth limits protect the
worker from excessively complex shapes. `AllAsync` is unrestricted, so prefer
pagination for potentially large collections. Entity/field registration restricts
query shape and is not an authorization policy: use broker permissions and
application data-access restrictions appropriate to the service. Existing
NATS request deadlines apply to database execution. All generic terminal methods
accept an optional CancellationToken. EF Core uses async count and page queries,
and captured wire values are parameterized to reuse compiled query shapes.
The worker catalog is frozen at registration. Concurrent API callers share a
single catalog refresh; after a failed refresh, retries are briefly delayed.
