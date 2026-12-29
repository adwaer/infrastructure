using Cqrs.Domain.Features.Ordering.Aggregates;
using Cqrs.Domain.Features.Ordering.Commands;
using Cqrs.Domain.Features.Ordering.Models;
using Cqrs.Domain.Features.Ordering.Specifications;
using In.Cqrs;
using In.DDD;

namespace Cqrs.CommandHandlers.Features.Ordering;

public class ChangeBalanceHandler(IDomainUow<UserAggregate, UserBalance> domainUow)
    : ICommandHandler<ChangeBalanceCmd, ChangeBalanceResult>
{
    public async Task<ChangeBalanceResult> HandleAsync(ChangeBalanceCmd message, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var validation = message.Validate();
        if (validation.IsFailure)
            return new(false, validation.Error);

        var repository = domainUow.Repository;
        var aggregate = await repository.FindOne(UserBalanceSpecifications.ForUser(message.UserId), cancellationToken);
        aggregate ??= repository.Add(new UserBalance { UserId = message.UserId });
        var result = aggregate.ChangeBalance(message.Amount);
        if (result.IsFailure)
            return new(false, result.Error);

        if (!aggregate.IsNew)
            repository.Update(aggregate);
        cancellationToken.ThrowIfCancellationRequested();
        await domainUow.Commit(cancellationToken);
        return new(true);
    }
}
