# In.Cqrs

The unified CQRS API replaces the separate command and query projects.
The three core and transport projects are part of the repository's `Infrastructure.sln` and
packaged as `In.Infrastructure.Cqrs`, `In.Infrastructure.Cqrs.Simple` and
`In.Infrastructure.Cqrs.Nats`. Previous published package versions remain
available to historical consumers:

- `In.Cqrs` — request/handler contracts, dispatcher, registry, DI and execution pipeline.
- `In.Cqrs.Simple` — local, scoped execution.
- `In.Cqrs.Nats` — typed request-reply over the modern NATS client.

All three target .NET 8. There is no dependency on a repository, EF Core,
ASP.NET HTTP context or a specific result type in the core package.

## Local execution

```csharp
using In.Cqrs;
using In.Cqrs.Simple;

services.AddSimpleCqrs()
    .AddCommand<CreateOrder, Guid, CreateOrderHandler>("orders.create.v1")
    .AddQuery<GetOrder, Order, GetOrderHandler>("orders.get.v1");

public sealed record CreateOrder(string Name) : ICommand<Guid>;

public sealed class CreateOrderHandler : ICommandHandler<CreateOrder, Guid>
{
    public Task<Guid> HandleAsync(CreateOrder request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(Guid.NewGuid());
    }
}
```

Inject `IRequestDispatcher` into a scoped caller and call
`await dispatcher.SendAsync(new CreateOrder("example"), ct)` or
`await dispatcher.AskAsync(query, ct)`. For commands with no response, use
`ICommand<Unit>` and return `Unit.Value`.

Register `IPipelineBehavior<TRequest, TResponse>` using standard DI.
Behaviors run in registration order around the handler, in its execution
scope. Local execution uses the caller's scope. A NATS responder creates an
async DI scope for each incoming message. The framework does not persist
commands, serialize payloads for audit or impose transaction or retry policies.
A business failure can be represented by the application's own typed result.

## NATS transport

Use explicit, stable subjects and compatible DTOs on both sides. A requester
registers only its message contracts:

```csharp
using In.Cqrs;
using In.Cqrs.Nats;

services.AddNatsCqrs(new NatsCqrsOptions
{
    Url = "nats://127.0.0.1:4222",
    RequestTimeout = TimeSpan.FromSeconds(30)
})
.AddCommand<CreateOrder, Guid>("orders.create.v1");
```

A worker registers its local handlers and starts the hosted responders:

```csharp
services.AddNatsCqrs(new NatsCqrsOptions
{
    Url = "nats://127.0.0.1:4222",
    QueueGroup = "orders",
    MaxConcurrencyPerSubject = 16,
    PendingMessagesPerSubject = 256,
    MaxInFlightPerSubject = 256,
    MaxConcurrentHandlers = 256
})
.AddNatsCqrsResponders()
.AddCommand<CreateOrder, Guid, CreateOrderHandler>("orders.create.v1");
```

The same dispatch methods work with either transport. NATS handles response
correlation through its asynchronous request-reply API. The client shares one
connection, awaits replies with cancellation and a finite deadline, and a
worker uses an asynchronous subscription with bounded pending messages and
concurrency per subject. The client waits asynchronously for a per-subject
admission permit, including the time spent waiting in its request deadline.
The worker rejects full subscriptions or exhausted handler capacity with
`RemoteCqrsException` code `overloaded`; a full subscription cannot block the
connection reader. A reply larger than the broker payload limit returns
`response_too_large`. Queue groups distribute requests among replicas.
The wire envelope contains the request payload and deadline; reply envelopes
carry a typed result or a sanitized error code. Incoming messages cannot select
CLR types by name.

A caller cancellation stops the local wait. The remote worker receives the
deadline and cooperatively cancels when it expires; an early cancellation at
the caller is not transmitted as a separate cancellation signal. Handler
exceptions propagate locally and become `RemoteCqrsException` remotely.
Timeouts are reported as `TimeoutException`; absence of a NATS responder
remains a distinct broker exception.

NATS Core request-reply does not guarantee durable delivery or exactly-once
command effects. A timeout can leave the command outcome unknown. The
framework does not automatically retry commands. Durable workflows and
idempotency belong to a separate mechanism (for example JetStream and an
application-level inbox/outbox). Configure broker authentication, TLS and
subject permissions for the actual deployment.

## Tests

Run these commands from the repository root.

```sh
dotnet test Infrastructure.sln --filter Category!=Integration
```

For integration tests, start a separate local broker and supply its URL:

```sh
nats-server -a 127.0.0.1 -p 4222
NATS_TEST_URL=nats://127.0.0.1:4222 dotnet test Infrastructure.sln
```

The integration suite verifies request/reply for both command and query,
DI isolation, pipeline order, concurrent response correlation, queue group
distribution, cancellation, deadline expiry and failure reporting.

The two executable web examples and HTTP flow tests are documented in
[examples/README.MD](../examples/README.MD). They share the same balance handlers
and exercise Simple and NATS with separate API and worker processes.

The optional [generic NATS query integration](In.Cqrs.Nats.Queries/README.md) exposes
`IQueryBuilder.ForGeneric<TEntity>()` through NATS with an allowlisted catalog.
