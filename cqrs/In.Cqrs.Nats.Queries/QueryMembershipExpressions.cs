using System.Collections;
using System.Linq.Expressions;
using System.Text.Json;

namespace In.Cqrs.Nats.Queries;

internal static class QueryMembershipExpressions
{
    private const int MaxValues = 1000;

    internal static QueryNode? TryEncode(MethodCallExpression call, ParameterExpression parameter)
    {
        Expression collection;
        Expression item;
        if (call.Method.DeclaringType == typeof(Enumerable) && call.Method.Name == nameof(Enumerable.Contains) && call.Arguments.Count == 2)
        {
            collection = call.Arguments[0];
            item = call.Arguments[1];
        }
        else if (call.Object is not null && call.Object.Type.IsGenericType &&
                 call.Object.Type.GetGenericTypeDefinition() == typeof(List<>) && call.Method.Name == "Contains" && call.Arguments.Count == 1)
        {
            collection = call.Object;
            item = call.Arguments[0];
        }
        else return null;

        if (!ScalarTypes.IsScalar(item.Type)) throw new NotSupportedException("Membership requires scalar values");
        object? captured;
        if (collection is NewArrayExpression { NodeType: ExpressionType.NewArrayInit } array)
        {
            captured = array.Expressions.Select(value => QueryExpressions.TryCapturedValue(value, out var element)
                ? element : throw new NotSupportedException("Membership requires captured scalar values")).ToArray();
        }
        else if (!QueryExpressions.TryCapturedValue(collection, out captured))
            throw new NotSupportedException("Membership requires a captured collection");

        if (captured is not IEnumerable items) throw new NotSupportedException("Membership requires a non-null collection");
        var elements = items.Cast<object?>().Take(MaxValues + 1).ToArray();
        if (elements.Length > MaxValues) throw new NotSupportedException("Too many membership values");
        var list = Array.CreateInstance(item.Type, elements.Length);
        for (var index = 0; index < elements.Length; index++) list.SetValue(elements[index], index);
        return new("in", Type: ScalarTypes.Name(item.Type), Value: JsonSerializer.SerializeToElement(list, list.GetType()),
            Left: QueryExpressions.Encode(item, parameter));
    }

    internal static Expression Decode(QueryNode node, Expression item)
    {
        var elementType = ScalarTypes.Resolve(node.Type);
        var arrayType = elementType.MakeArrayType();
        var elements = node.Value?.Deserialize(arrayType) as Array;
        if (elements is null || elements.Length > MaxValues || item.Type != elementType)
            throw new InvalidOperationException("Invalid membership values");
        return Expression.Call(typeof(Enumerable), nameof(Enumerable.Contains), new[] { elementType },
            QueryParameter.Capture(arrayType, elements), item);
    }
}
