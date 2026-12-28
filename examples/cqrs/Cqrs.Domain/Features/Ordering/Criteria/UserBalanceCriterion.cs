using In.Cqrs;
using Cqrs.Domain.Features.Ordering.QueryResult;

namespace Cqrs.Domain.Features.Ordering.Criteria
{
    public class UserBalanceCriterion : IQuery<UserBalanceQueryResult>
    {
        public int UserId { get; }

        public UserBalanceCriterion(int userId)
        {
            UserId = userId;
        }
    }
}