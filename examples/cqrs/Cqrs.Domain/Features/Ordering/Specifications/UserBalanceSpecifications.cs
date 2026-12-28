using In.Specifications;

namespace Cqrs.Domain.Features.Ordering.Specifications
{
    public static class UserBalanceSpecifications
    {
        public static Specification<Models.UserBalance> AtLeast(decimal amount)
        {
            return new DomainSpecification<Models.UserBalance>(ub => ub.Balance >= amount);
        }

        public static Specification<Models.UserBalance> ForUser(int userId)
        {
            return new DomainSpecification<Models.UserBalance>(ub => ub.UserId == userId);
        }
    }
}