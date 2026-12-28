using Cqrs.Domain.Features.Ordering.Criteria;
using Cqrs.Domain.Features.Ordering.QueryResult;
using Cqrs.QueryHandlers.Features.Ordering;
using In.Cqrs;

namespace Cqrs.Nats;

internal sealed class NatsBalanceListReader(IRequestDispatcher dispatcher) : IBalanceListReader
{
    public Task<BalancePage> ReadAsync(ListBalancesQuery request, CancellationToken cancellationToken) =>
        dispatcher.AskAsync(request, cancellationToken);
}
