using System.Linq.Expressions;
using System.Reflection;
using System.Text.Json;
using In.DataAccess.Entity.Abstract;
using In.DataAccess.Queries;
using In.Specifications;
using Microsoft.Extensions.DependencyInjection;

namespace In.Cqrs.Nats.Queries;

internal sealed class QuerySource<TEntity> : QuerySourceRegistration where TEntity : class, IHasKey
{
    public QuerySource(string name, bool allowEntityResults, string[] fields, int maxPageSize) : base(name, allowEntityResults, fields, maxPageSize)
    {
        foreach (var field in Fields)
        {
            var property = typeof(TEntity).GetProperty(field, BindingFlags.Instance | BindingFlags.Public);
            if (property is null || property.GetIndexParameters().Length != 0 || property.GetMethod?.IsPublic != true || !ScalarTypes.IsScalar(property.PropertyType))
                throw new ArgumentException($"Invalid query field {typeof(TEntity).Name}.{field}");
        }
    }

    internal override Task<GenericQueryReply> ExecuteAsync(IServiceProvider services, GenericQueryRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (request.Filters is null || request.Orders is null || request.Filters.Length > 32 || request.Orders.Length > 16)
            throw new InvalidOperationException("Invalid generic query shape");
        var builder = services.GetRequiredService<IGenericQueryBuilder<TEntity>>();
        var parameter = Expression.Parameter(typeof(TEntity), "entity");
        foreach (var filter in request.Filters)
            builder = builder.Where(new RemoteSpecification(Expression.Lambda<Func<TEntity, bool>>(QueryExpressions.Decode(filter, parameter, Fields), parameter)));

        var ordered = false;
        foreach (var order in request.Orders)
        {
            if (order.ThenBy && !ordered) throw new InvalidOperationException("ThenBy requires OrderBy");
            var key = QueryExpressions.Decode(order.Key, parameter, Fields);
            var selector = Expression.Lambda(key, parameter);
            var method = typeof(IGenericQueryBuilder<TEntity>).GetMethod(order.ThenBy ? "ThenBy" : "OrderBy")!;
            builder = (IGenericQueryBuilder<TEntity>)method.MakeGenericMethod(key.Type).Invoke(builder, new object[] { selector, order.Descending })!;
            ordered = true;
        }

        if (request.Projection is null)
        {
            if (!AllowEntityResults && request.Operation is not ("count" or "sum" or "average"))
                throw new InvalidOperationException("Entity results are not enabled for this query source");
            return ExecuteTerminalAsync<TEntity>(builder, request, parameter, Fields, cancellationToken);
        }

        var projection = request.Projection;
        var resultType = projection.Kind == "scalar" ? ScalarTypes.Resolve(projection.Type) : ProjectionType(projection.Type);
        var execute = typeof(QuerySource<TEntity>).GetMethod(nameof(ExecuteProjectionAsync), BindingFlags.Instance | BindingFlags.NonPublic)!;
        return (Task<GenericQueryReply>)execute.MakeGenericMethod(resultType).Invoke(this, new object[] { builder, request, parameter, cancellationToken })!;
    }

    private Task<GenericQueryReply> ExecuteProjectionAsync<TResult>(IGenericQueryBuilder<TEntity> builder,
        GenericQueryRequest request, ParameterExpression parameter, CancellationToken cancellationToken)
    {
        var projection = request.Projection!;
        IGenericQuery<TResult> query;
        if (projection.Kind == "mapped")
        {
            var method = typeof(IGenericQueryBuilder<TEntity>).GetMethod("ProjectTo")!;
            query = (IGenericQuery<TResult>)method.MakeGenericMethod(typeof(TResult)).Invoke(builder, null)!;
        }
        else
        {
            var body = DecodeProjection<TResult>(projection, parameter);
            query = builder.Select(Expression.Lambda<Func<TEntity, TResult>>(body, parameter));
        }
        var resultParameter = Expression.Parameter(typeof(TResult), "result");
        var resultFields = typeof(TResult).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.GetIndexParameters().Length == 0 && ScalarTypes.IsScalar(p.PropertyType))
            .Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        return ExecuteTerminalAsync(query, request, resultParameter, resultFields, cancellationToken);
    }

    private Expression DecodeProjection<TResult>(QueryProjection projection, ParameterExpression parameter)
    {
        if (projection.Values is null || projection.Values.Length > 32) throw new InvalidOperationException("Invalid query projection");
        var values = projection.Values.Select(node => QueryExpressions.Decode(node, parameter, Fields)).ToArray();
        if (projection.Kind == "scalar" && values.Length == 1 && values[0].Type == typeof(TResult)) return values[0];
        if (projection.Kind == "new")
        {
            var constructor = typeof(TResult).GetConstructor(values.Select(v => v.Type).ToArray())
                ?? throw new InvalidOperationException("Projection constructor is not registered");
            return Expression.New(constructor, values);
        }
        if (projection.Kind == "init" && projection.Members is not null && projection.Members.Length == values.Length)
        {
            var members = projection.Members.Select((name, index) =>
            {
                var property = typeof(TResult).GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
                if (property?.SetMethod is null || !property.SetMethod.IsPublic || property.PropertyType != values[index].Type)
                    throw new InvalidOperationException("Invalid projection property");
                return Expression.Bind(property, values[index]);
            });
            return Expression.MemberInit(Expression.New(typeof(TResult)), members);
        }
        throw new InvalidOperationException("Unsupported query projection");
    }

    private async Task<GenericQueryReply> ExecuteTerminalAsync<T>(IGenericQuery<T> query, GenericQueryRequest request,
        ParameterExpression parameter, IReadOnlySet<string> fields, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        switch (request.Operation)
        {
            case "first": return Reply(await query.FirstOrDefaultAsync());
            case "all": return Reply((await query.AllAsync()).ToArray());
            case "count": return Reply(await query.CountAsync());
            case "min": return Reply(await query.MinAsync());
            case "max": return Reply(await query.MaxAsync());
            case "sum":
            case "average":
                var selector = request.Selector ?? throw new InvalidOperationException("Missing aggregate selector");
                var body = selector.Kind == "parameter" && ScalarTypes.IsScalar(typeof(T))
                    ? parameter : QueryExpressions.Decode(selector, parameter, fields);
                var aggregate = Expression.Lambda<Func<T, decimal>>(body, parameter);
                return Reply(request.Operation == "sum" ? await query.SumAsync(aggregate) : await query.AverageAsync(aggregate));
            case "page":
                if (request.Page < 1 || request.PageSize < 1 || request.PageSize > MaxPageSize || (long)(request.Page - 1) * request.PageSize > int.MaxValue)
                    throw new InvalidOperationException("Invalid page parameters");
                var page = await query.PagedAsync(request.Page, request.PageSize);
                return new GenericQueryReply(JsonSerializer.SerializeToElement(page.ToArray()), page.TotalItemCount);
            default: throw new InvalidOperationException("Unsupported generic query operation");
        }
    }

    private static GenericQueryReply Reply<T>(T value) => new(JsonSerializer.SerializeToElement(value));
    private sealed class RemoteSpecification(Expression<Func<TEntity, bool>> expression) : Specification<TEntity>
    {
        public override Expression<Func<TEntity, bool>> ToExpression() => expression;
    }
}
