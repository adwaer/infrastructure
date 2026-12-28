using Cqrs.Domain.Features.Ordering.Criteria;
using Cqrs.QueryHandlers.Features.Ordering;
using Microsoft.AspNetCore.Mvc;

namespace Web.Infrastructure;

[ApiController]
[Route("balances")]
public sealed class BalancesController(IBalanceListReader reader) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken cancellationToken,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] decimal? minBalance = null)
    {
        var query = new ListBalancesQuery(page, pageSize, minBalance);
        if (!query.IsValid()) return BadRequest("Invalid pagination");
        return Ok(await reader.ReadAsync(query, cancellationToken));
    }
}
