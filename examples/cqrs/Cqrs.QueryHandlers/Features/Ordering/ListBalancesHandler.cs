using Cqrs.Domain.Features.Ordering.Criteria;
using Cqrs.Domain.Features.Ordering.QueryResult;
using In.Cqrs;

namespace Cqrs.QueryHandlers.Features.Ordering;

public sealed class ListBalancesHandler(BalanceListReader reader)
    : IQueryHandler<ListBalancesQuery, BalancePage>
{
    public Task<BalancePage> HandleAsync(ListBalancesQuery request, CancellationToken cancellationToken) =>
        reader.ReadAsync(request, cancellationToken);
}
