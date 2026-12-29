using System.Linq.Expressions;
using System.Reflection;
using In.DataAccess.Entity.Abstract;
using In.DataAccess.Queries;

namespace In.Cqrs.Nats.Queries;

internal abstract class QueryNavigationRegistration(string path, QuerySourceRegistration target)
{
    internal string Path { get; } = path;
    internal QuerySourceRegistration Target { get; } = target;
    internal abstract object Apply(object builder);

    internal static QueryNavigationRegistration Create(QuerySourceRegistration source, QuerySourceRegistration target, LambdaExpression selector)
    {
        var type = typeof(QueryNavigationRegistration<,>).MakeGenericType(source.EntityType, target.EntityType);
        return (QueryNavigationRegistration)Activator.CreateInstance(type, GetPath(selector), target, selector)!;
    }

    internal static string GetPath(LambdaExpression selector, bool allowBoxing = false)
    {
        var parts = new Stack<string>();
        Expression? current = selector.Body;
        // A reference upcast changes only the static result type, not the property path.
        if (current is UnaryExpression { NodeType: ExpressionType.Convert, Method: null } conversion &&
            (conversion.Type.IsAssignableFrom(conversion.Operand.Type) || allowBoxing && conversion.Type == typeof(object)))
            current = conversion.Operand;
        while (current is MemberExpression { Member: PropertyInfo property } member)
        {
            if (property.GetMethod?.IsPublic != true || property.GetMethod.IsStatic || property.GetIndexParameters().Length != 0)
                throw new NotSupportedException("Navigation must use readable public instance properties");
            parts.Push(property.Name);
            current = member.Expression;
        }
        if (parts.Count == 0 || current != selector.Parameters[0])
            throw new NotSupportedException("Navigation must be a registered entity property path");
        return string.Join('.', parts);
    }
}

internal sealed class QueryNavigationRegistration<TEntity, TTarget>(string path, QuerySourceRegistration target,
    Expression<Func<TEntity, TTarget>> selector) : QueryNavigationRegistration(path, target)
    where TEntity : class, IHasKey where TTarget : class, IHasKey
{
    internal override object Apply(object builder) => ((IGenericQueryBuilder<TEntity>)builder).SwitchEntity(selector);
}
