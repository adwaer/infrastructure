using Cqrs.Domain.Features.Ordering.Commands;
using Cqrs.Domain.Features.Ordering.Criteria;
using In.Cqrs;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http;

namespace Web.Infrastructure;

[ApiController]
[Route("user/{id}/balance")]
public class UserBalanceController(IRequestDispatcher dispatcher) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(decimal), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(string), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Get(int id, CancellationToken cancellationToken)
    {
        if (id <= 0) return BadRequest("Invalid user");
        var result = await dispatcher.AskAsync(new UserBalanceCriterion(id), cancellationToken);
        return Ok(result.Balance);
    }

    [HttpPost]
    [Consumes("application/x-www-form-urlencoded", "multipart/form-data")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(string), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Post(int id, [FromForm] decimal amount, CancellationToken cancellationToken)
    {
        var result = await dispatcher.SendAsync(new ChangeBalanceCmd(id, amount), cancellationToken);
        return result.IsSuccess ? NoContent() : BadRequest(result.Error);
    }
}
