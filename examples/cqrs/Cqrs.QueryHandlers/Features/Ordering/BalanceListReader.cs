using Cqrs.Domain.Features.Ordering.Criteria;
using Cqrs.Domain.Features.Ordering.Models;
using Cqrs.Domain.Features.Ordering.QueryResult;
using Cqrs.Domain.Features.Ordering.Specifications;
using In.DataAccess.Queries;

namespace Cqrs.QueryHandlers.Features.Ordering;

public sealed class BalanceListReader(IQueryBuilder queryBuilder) : IBalanceListReader
{
    public async Task<BalancePage> ReadAsync(ListBalancesQuery request, CancellationToken cancellationToken)
    {
        if (!request.IsValid()) throw new ArgumentOutOfRangeException(nameof(request));
        cancellationToken.ThrowIfCancellationRequested();

        var builder = queryBuilder.ForGeneric<UserBalance>();
        if (request.MinBalance is decimal minimum)
            builder.Where(UserBalanceSpecifications.AtLeast(minimum));

        var page = await builder
            .OrderBy(balance => balance.UserId)
            .Select(balance => new BalanceItem(balance.UserId, balance.Balance))
            .PagedAsync(request.Page, request.PageSize);

        return new BalancePage(page.ToArray(), page.TotalItemCount, request.Page, request.PageSize);
    }
}
