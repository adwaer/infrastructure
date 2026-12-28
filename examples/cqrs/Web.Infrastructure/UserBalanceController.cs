using Cqrs.Domain.Features.Ordering.Commands;
using Cqrs.Domain.Features.Ordering.Criteria;
using In.Cqrs;
using Microsoft.AspNetCore.Mvc;

namespace Web.Infrastructure;

[ApiController]
[Route("user/{id}/balance")]
public class UserBalanceController(IRequestDispatcher dispatcher) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(int id, CancellationToken cancellationToken)
    {
        if (id <= 0) return BadRequest("Invalid user");
        var result = await dispatcher.AskAsync(new UserBalanceCriterion(id), cancellationToken);
        return Ok(result.Balance);
    }

    [HttpPost]
    public async Task<IActionResult> Post(int id, [FromForm] decimal amount, CancellationToken cancellationToken)
    {
        var result = await dispatcher.SendAsync(new ChangeBalanceCmd(id, amount), cancellationToken);
        return result.IsSuccess ? NoContent() : BadRequest(result.Error);
    }
}
