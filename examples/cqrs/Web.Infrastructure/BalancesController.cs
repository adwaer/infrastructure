using Cqrs.Domain.Features.Ordering.Models;
using Cqrs.Domain.Features.Ordering.QueryResult;
using Cqrs.Domain.Features.Ordering.Specifications;
using In.DataAccess.Queries;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http;

namespace Web.Infrastructure;

[ApiController]
[Route("balances")]
public sealed class BalancesController(IQueryBuilder queryBuilder) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(BalancePage), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(string), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Get(CancellationToken cancellationToken,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] decimal? minBalance = null,
        [FromQuery] bool mapped = false)
    {
        if (page < 1 || pageSize is < 1 or > 100 || (long)(page - 1) * pageSize > int.MaxValue)
            return BadRequest("Invalid pagination");
        cancellationToken.ThrowIfCancellationRequested();

        var query = queryBuilder.ForGeneric<UserBalance>();
        if (minBalance is { } minimum) query = query.Where(UserBalanceSpecifications.AtLeast(minimum));
        query = query.OrderBy(balance => balance.UserId);
        var projection = mapped ? query.ProjectTo<BalanceItem>() : query.Select(balance => new BalanceItem(balance.UserId, balance.Balance));
        var result = await projection.PagedAsync(page, pageSize, cancellationToken);
        return Ok(new BalancePage(result.ToArray(), result.TotalItemCount, page, pageSize));
    }

    [HttpGet("summary")]
    [ProducesResponseType(typeof(BalanceSummary), StatusCodes.Status200OK)]
    public async Task<IActionResult> Summary(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var values = queryBuilder.ForGeneric<UserBalance>().Select(balance => balance.Balance);
        var count = await values.CountAsync(cancellationToken);
        var sum = await values.SumAsync(balance => balance, cancellationToken);
        decimal? min = count > 0 ? await values.MinAsync(cancellationToken) : null;
        decimal? max = count > 0 ? await values.MaxAsync(cancellationToken) : null;
        decimal? average = count > 0 ? await values.AverageAsync(balance => balance, cancellationToken) : null;
        return Ok(new BalanceSummary(count, sum, min, max, average));
    }
}
