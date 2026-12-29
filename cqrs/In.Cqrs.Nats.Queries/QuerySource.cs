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
    private static readonly MethodInfo OrderByMethod = typeof(IGenericQueryBuilder<TEntity>).GetMethod(nameof(IGenericQueryBuilder<TEntity>.OrderBy))!;
    private static readonly MethodInfo ThenByMethod = typeof(IGenericQueryBuilder<TEntity>).GetMethod(nameof(IGenericQueryBuilder<TEntity>.ThenBy))!;
    private static readonly MethodInfo OfTypeMethod = typeof(IGenericQueryBuilder<TEntity>).GetMethod(nameof(IGenericQueryBuilder<TEntity>.OfType))!;
    private static readonly MethodInfo ProjectToMethod = typeof(IGenericQueryBuilder<TEntity>).GetMethod(nameof(IGenericQueryBuilder<TEntity>.ProjectTo))!;
    private static readonly MethodInfo ExecuteProjectionMethod = typeof(QuerySource<TEntity>).GetMethod(nameof(ExecuteProjectionAsync), BindingFlags.Instance | BindingFlags.NonPublic)!;

    public QuerySource(string name, bool allowEntityResults, string[] fields, int maxPageSize) : base(name, allowEntityResults, fields, maxPageSize)
    {
        foreach (var field in Fields)
        {
            var property = typeof(TEntity).GetProperty(field, BindingFlags.Instance | BindingFlags.Public);
            if (property is null || property.GetIndexParameters().Length != 0 || property.GetMethod?.IsPublic != true || !ScalarTypes.IsScalar(property.PropertyType))
                throw new ArgumentException($"Invalid query field {typeof(TEntity).Name}.{field}");
        }
    }

    internal override Type EntityType => typeof(TEntity);

    internal override object CreateBuilder(IServiceProvider services) =>
        services.GetRequiredService<IGenericQueryBuilder<TEntity>>();

    internal override object ApplyFilter(object builder, QueryFilter filter)
    {
        var parameter = Expression.Parameter(typeof(TEntity), "entity");
        var expression = Expression.Lambda<Func<TEntity, bool>>(QueryExpressions.Decode(filter.Predicate, parameter, Fields), parameter);
        return ((IGenericQueryBuilder<TEntity>)builder).Where(new RemoteSpecification(expression));
    }

    internal override object ApplyOrder(object builder, QueryOrder order)
    {
        var parameter = Expression.Parameter(typeof(TEntity), "entity");
        var key = QueryExpressions.Decode(order.Key, parameter, Fields);
        var selector = Expression.Lambda(key, parameter);
        var method = order.ThenBy ? ThenByMethod : OrderByMethod;
        return method.MakeGenericMethod(key.Type).Invoke(builder, BindingFlags.DoNotWrapExceptions, null,
            new object[] { selector, order.Descending }, null)!;
    }

    internal override object ApplyDerivedType(object builder, QuerySourceRegistration target)
    {
        if (!typeof(TEntity).IsAssignableFrom(target.EntityType))
            throw new InvalidOperationException("Generic query target is not derived from the current entity");
        return OfTypeMethod.MakeGenericMethod(target.EntityType).Invoke(builder, BindingFlags.DoNotWrapExceptions, null, null, null)!;
    }

    internal override Task<GenericQueryReply> ExecuteAsync(object value, GenericQueryRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var builder = (IGenericQueryBuilder<TEntity>)value;
        var parameter = Expression.Parameter(typeof(TEntity), "entity");
        if (request.Projection is null)
        {
            if (!AllowEntityResults && request.Operation is not ("count" or "sum" or "average"))
                throw new InvalidOperationException("Entity results are not enabled for this query source");
            return ExecuteTerminalAsync<TEntity>(builder, request, parameter, Fields, cancellationToken);
        }

        var projection = request.Projection;
        var resultType = projection.Kind == "scalar" ? ScalarTypes.Resolve(projection.Type) : ProjectionType(projection.Type);
        return (Task<GenericQueryReply>)ExecuteProjectionMethod.MakeGenericMethod(resultType).Invoke(this,
            BindingFlags.DoNotWrapExceptions, null, new object[] { builder, request, parameter, cancellationToken }, null)!;
    }

    private Task<GenericQueryReply> ExecuteProjectionAsync<TResult>(IGenericQueryBuilder<TEntity> builder,
        GenericQueryRequest request, ParameterExpression parameter, CancellationToken cancellationToken)
    {
        var projection = request.Projection!;
        IGenericQuery<TResult> query;
        if (projection.Kind == "mapped")
        {
            query = (IGenericQuery<TResult>)ProjectToMethod.MakeGenericMethod(typeof(TResult)).Invoke(builder,
                BindingFlags.DoNotWrapExceptions, null, null, null)!;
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
            case "first": return Reply(await query.FirstOrDefaultAsync(cancellationToken));
            case "all": return Reply((await query.AllAsync(cancellationToken)).ToArray());
            case "count": return Reply(await query.CountAsync(cancellationToken));
            case "min": return Reply(await query.MinAsync(cancellationToken));
            case "max": return Reply(await query.MaxAsync(cancellationToken));
            case "sum":
            case "average":
                var selector = request.Selector ?? throw new InvalidOperationException("Missing aggregate selector");
                var body = selector.Kind == "parameter" && ScalarTypes.IsScalar(typeof(T))
                    ? parameter : QueryExpressions.Decode(selector, parameter, fields);
                var aggregate = Expression.Lambda<Func<T, decimal>>(body, parameter);
                return Reply(request.Operation == "sum" ? await query.SumAsync(aggregate, cancellationToken) : await query.AverageAsync(aggregate, cancellationToken));
            case "page":
                if (request.Page < 1 || request.PageSize < 1 || request.PageSize > MaxPageSize || (long)(request.Page - 1) * request.PageSize > int.MaxValue)
                    throw new InvalidOperationException("Invalid page parameters");
                var page = await query.PagedAsync(request.Page, request.PageSize, cancellationToken);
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
