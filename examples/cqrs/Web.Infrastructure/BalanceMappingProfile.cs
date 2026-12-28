using AutoMapper;
using Cqrs.Domain.Features.Ordering.Models;
using Cqrs.Domain.Features.Ordering.QueryResult;

namespace Web.Infrastructure;

public sealed class BalanceMappingProfile : Profile
{
    public BalanceMappingProfile() => CreateMap<UserBalance, BalanceItem>();
}
