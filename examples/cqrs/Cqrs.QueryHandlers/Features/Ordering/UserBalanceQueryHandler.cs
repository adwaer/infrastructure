using System.Threading.Tasks;
using Cqrs.Domain.Features.Ordering.Criteria;
using Cqrs.Domain.Features.Ordering.Models;
using Cqrs.Domain.Features.Ordering.QueryResult;
using Cqrs.Domain.Features.Ordering.Specifications;
using In.Cqrs;
using In.DataAccess.Queries;
using System.Threading;

namespace Cqrs.QueryHandlers.Features.Ordering
{
    public class UserBalanceQueryHandler: IQueryHandler<UserBalanceCriterion, UserBalanceQueryResult>
    {
        private readonly IQueryBuilder _queryBuilder;

        public UserBalanceQueryHandler(IQueryBuilder queryBuilder)
        {
            _queryBuilder = queryBuilder;
        }

        public async Task<UserBalanceQueryResult> HandleAsync(UserBalanceCriterion criterion, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var balance = await _queryBuilder.ForGeneric<UserBalance>()
                .Where(UserBalanceSpecifications.ForUser(criterion.UserId))
                .FirstOrDefaultAsync();
            
            return new UserBalanceQueryResult(balance?.Balance ?? 0);
        }
    }
}