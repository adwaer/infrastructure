namespace Cqrs.Domain.Features.Ordering.Commands;

public sealed record ChangeBalanceResult(bool IsSuccess, string Error = null);
