namespace Cqrs.Domain.Features.Ordering.QueryResult;

public sealed record BalanceItem(int UserId, decimal Balance);

public sealed record BalancePage(BalanceItem[] Items, int TotalCount, int Page, int PageSize);
