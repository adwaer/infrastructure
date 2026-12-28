using In.Cqrs;
using In.FunctionalCSharp;

namespace Cqrs.Domain.Features.Ordering.Commands;

public sealed record ChangeBalanceCmd(int UserId, decimal Amount) : ICommand<ChangeBalanceResult>
{
    public Result Validate() => ParametersValidation.Validate(
        ParametersValidation.Ensure(() => UserId > 0, "Invalid user"),
        ParametersValidation.NotDefaultValue(Amount, nameof(Amount)))
        .Combine();
}
