using System.Linq.Expressions;
using In.DataAccess.Entity.Abstract;
using In.DataAccess.Queries;
using In.Specifications;

namespace In.Cqrs.Nats.Queries;

internal sealed class RemoteEntityQuery<TEntity>(IRequestDispatcher dispatcher, QuerySourceRegistration source)
    : RemoteQuery<TEntity>(dispatcher, new GenericQueryRequest(source.Name, [], [], null, "first"), source.MaxPageSize), IGenericQueryBuilder<TEntity>
    where TEntity : class, IHasKey
{
    public IGenericQueryBuilder<TEntity> Where(Specification<TEntity> specification)
    {
        var expression = specification.ToExpression();
        Request = Request with { Filters = [.. Request.Filters, QueryExpressions.Encode(expression.Body, expression.Parameters[0])] };
        return this;
    }

    public IGenericQueryBuilder<TEntity> OrderBy<TKey>(Expression<Func<TEntity, TKey>> keySelector, bool descending = false) =>
        AddOrder(keySelector, descending, false);

    public IGenericQueryBuilder<TEntity> ThenBy<TKey>(Expression<Func<TEntity, TKey>> keySelector, bool descending = false) =>
        AddOrder(keySelector, descending, true);

    private IGenericQueryBuilder<TEntity> AddOrder<TKey>(Expression<Func<TEntity, TKey>> selector, bool descending, bool thenBy)
    {
        var order = new QueryOrder(QueryExpressions.Encode(selector.Body, selector.Parameters[0]), descending, thenBy);
        Request = Request with { Orders = thenBy ? [.. Request.Orders, order] : [order] };
        return this;
    }

    public IGenericQuery<TResult> Select<TResult>(Expression<Func<TEntity, TResult>> selector)
    {
        var parameter = selector.Parameters[0];
        QueryNode Encode(Expression expression) => QueryExpressions.Encode(expression, parameter);
        QueryProjection projection;
        if (ScalarTypes.IsScalar(typeof(TResult)))
            projection = new("scalar", ScalarTypes.Name(typeof(TResult)), [Encode(selector.Body)]);
        else if (selector.Body is NewExpression constructor)
            projection = new("new", source.ProjectionName(typeof(TResult)), constructor.Arguments.Select(Encode).ToArray());
        else if (selector.Body is MemberInitExpression init && init.NewExpression.Arguments.Count == 0 && init.Bindings.All(b => b is MemberAssignment))
        {
            var assignments = init.Bindings.Cast<MemberAssignment>().ToArray();
            projection = new("init", source.ProjectionName(typeof(TResult)), assignments.Select(a => Encode(a.Expression)).ToArray(),
                assignments.Select(a => a.Member.Name).ToArray());
        }
        else throw new NotSupportedException("Use a scalar, registered DTO constructor or registered DTO property projection");
        return new RemoteQuery<TResult>(Dispatcher, Request with { Projection = projection }, MaxPageSize);
    }

    public IGenericQuery<TResult> ProjectTo<TResult>() where TResult : class =>
        new RemoteQuery<TResult>(Dispatcher, Request with { Projection = new("mapped", source.ProjectionName(typeof(TResult)), []) }, MaxPageSize);

    public IGenericQueryBuilder<TResult> SwitchEntity<TResult>(Expression<Func<TEntity, TResult>> switchExpression)
        where TResult : class, IHasKey => throw new NotSupportedException("Remote navigation switching is not supported; register the target entity explicitly");

    public IGenericQueryBuilder<TResult> OfType<TResult>() where TResult : class, TEntity =>
        throw new NotSupportedException("Remote polymorphic queries require a separately registered entity");
}
