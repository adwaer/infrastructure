using Cqrs.Domain.Features.Ordering.QueryResult;
using In.Cqrs;

namespace Cqrs.Domain.Features.Ordering.Criteria;

public sealed record ListBalancesQuery(int Page, int PageSize, decimal? MinBalance) : IQuery<BalancePage>
{
    public bool IsValid() => Page > 0 && PageSize is > 0 and <= 100 && (long)(Page - 1) * PageSize <= int.MaxValue;
}
