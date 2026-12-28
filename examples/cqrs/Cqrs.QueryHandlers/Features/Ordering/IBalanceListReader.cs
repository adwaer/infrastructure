using Cqrs.Domain.Features.Ordering.Criteria;
using Cqrs.Domain.Features.Ordering.QueryResult;

namespace Cqrs.QueryHandlers.Features.Ordering;

public interface IBalanceListReader
{
    Task<BalancePage> ReadAsync(ListBalancesQuery request, CancellationToken cancellationToken);
}
