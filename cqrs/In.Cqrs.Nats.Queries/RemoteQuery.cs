using System.Linq.Expressions;
using System.Text.Json;
using In.DataAccess.Queries;
using X.PagedList;

namespace In.Cqrs.Nats.Queries;

internal class RemoteQuery<T>(IRequestDispatcher dispatcher, GenericQueryRequest request, int maxPageSize) : IGenericQuery<T>
{
    protected GenericQueryRequest Request { get; set; } = request;
    protected int MaxPageSize { get; } = maxPageSize;
    protected IRequestDispatcher Dispatcher { get; } = dispatcher;

    private async Task<TResult> ExecuteAsync<TResult>(string operation, QueryNode? selector = null)
    {
        var reply = await Dispatcher.AskAsync(Request with { Operation = operation, Selector = selector });
        return reply.Value.Deserialize<TResult>()!;
    }

    public Task<T> FirstOrDefaultAsync() => ExecuteAsync<T>("first");
    public async Task<IEnumerable<T>> AllAsync() => await ExecuteAsync<T[]>("all");
    public Task<int> CountAsync() => ExecuteAsync<int>("count");
    public Task<T> MinAsync() => ExecuteAsync<T>("min");
    public Task<T> MaxAsync() => ExecuteAsync<T>("max");
    public Task<decimal> AverageAsync(Expression<Func<T, decimal>> expression) =>
        ExecuteAsync<decimal>("average", QueryExpressions.Encode(expression.Body, expression.Parameters[0]));

    public Task<decimal> SumAsync(Expression<Func<T, decimal>> expression) =>
        ExecuteAsync<decimal>("sum", QueryExpressions.Encode(expression.Body, expression.Parameters[0]));

    public async Task<IPagedList<T>> PagedAsync(int pageNumber, int pageSize)
    {
        if (pageNumber < 1 || pageSize < 1 || pageSize > MaxPageSize || (long)(pageNumber - 1) * pageSize > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(pageSize), "Invalid page parameters");
        var reply = await Dispatcher.AskAsync(Request with { Operation = "page", Page = pageNumber, PageSize = pageSize });
        return new StaticPagedList<T>(reply.Value.Deserialize<T[]>()!, pageNumber, pageSize, reply.TotalCount);
    }
}

