using Cqrs.Domain.Features.Ordering.Criteria;
using Cqrs.Domain.Features.Ordering.Models;
using Cqrs.Domain.Features.Ordering.QueryResult;
using Cqrs.Domain.Features.Ordering.Specifications;
using In.Cqrs;
using In.DataAccess.Queries;

namespace Cqrs.QueryHandlers.Features.Ordering
{
    public class UserBalanceQueryHandler(IGenericQueryBuilder<UserBalance> queryBuilder)
        : IQueryHandler<UserBalanceCriterion, UserBalanceQueryResult>
    {
        public async Task<UserBalanceQueryResult> HandleAsync(UserBalanceCriterion criterion,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var balance = await queryBuilder
                .Where(UserBalanceSpecifications.ForUser(criterion.UserId))
                .FirstOrDefaultAsync(cancellationToken);

            return new UserBalanceQueryResult(balance?.Balance ?? 0);
        }
    }
}