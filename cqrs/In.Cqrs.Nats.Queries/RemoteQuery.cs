using System.Linq.Expressions;
using System.Text.Json;
using In.DataAccess.Queries;
using X.PagedList;

namespace In.Cqrs.Nats.Queries;

internal class RemoteQuery<T>(IRequestDispatcher dispatcher, IQueryClientCatalog catalog, GenericQueryRequest request) : IGenericQuery<T>
{
    protected GenericQueryRequest Request { get; set; } = request;
    protected IQueryClientCatalog Catalog { get; } = catalog;
    protected IRequestDispatcher Dispatcher { get; } = dispatcher;

    private async Task<TResult> ExecuteAsync<TResult>(string operation, CancellationToken cancellationToken, QueryNode? selector = null)
    {
        var reply = await Catalog.ExecuteAsync(Dispatcher, Request with { Operation = operation, Selector = selector }, cancellationToken);
        return reply.Value.Deserialize<TResult>()!;
    }

    public Task<T> FirstOrDefaultAsync(CancellationToken cancellationToken = default) => ExecuteAsync<T>("first", cancellationToken);
    public async Task<IEnumerable<T>> AllAsync(CancellationToken cancellationToken = default) => await ExecuteAsync<T[]>("all", cancellationToken);
    public Task<int> CountAsync(CancellationToken cancellationToken = default) => ExecuteAsync<int>("count", cancellationToken);
    public Task<T> MinAsync(CancellationToken cancellationToken = default) => ExecuteAsync<T>("min", cancellationToken);
    public Task<T> MaxAsync(CancellationToken cancellationToken = default) => ExecuteAsync<T>("max", cancellationToken);
    public Task<decimal> AverageAsync(Expression<Func<T, decimal>> expression, CancellationToken cancellationToken = default) =>
        ExecuteAsync<decimal>("average", cancellationToken, QueryExpressions.Encode(expression.Body, expression.Parameters[0]));

    public Task<decimal> SumAsync(Expression<Func<T, decimal>> expression, CancellationToken cancellationToken = default) =>
        ExecuteAsync<decimal>("sum", cancellationToken, QueryExpressions.Encode(expression.Body, expression.Parameters[0]));

    public async Task<IPagedList<T>> PagedAsync(int pageNumber, int pageSize, CancellationToken cancellationToken = default)
    {
        if (pageNumber < 1 || pageSize < 1 || pageSize > Catalog.MaxPageSize || (long)(pageNumber - 1) * pageSize > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(pageSize), "Invalid page parameters");
        var reply = await Catalog.ExecuteAsync(Dispatcher, Request with { Operation = "page", Page = pageNumber, PageSize = pageSize }, cancellationToken);
        return new StaticPagedList<T>(reply.Value.Deserialize<T[]>()!, pageNumber, pageSize, reply.TotalCount);
    }
}

