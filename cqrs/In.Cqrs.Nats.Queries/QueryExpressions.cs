using System.Linq.Expressions;
using System.Reflection;
using System.Text.Json;

namespace In.Cqrs.Nats.Queries;

internal static class QueryExpressions
{
    private static readonly HashSet<ExpressionType> BinaryOperators =
    [
        ExpressionType.Equal, ExpressionType.NotEqual, ExpressionType.GreaterThan, ExpressionType.GreaterThanOrEqual,
        ExpressionType.LessThan, ExpressionType.LessThanOrEqual, ExpressionType.AndAlso, ExpressionType.OrElse,
        ExpressionType.Add, ExpressionType.Subtract, ExpressionType.Multiply, ExpressionType.Divide,
        ExpressionType.Modulo, ExpressionType.Coalesce
    ];
    private static readonly HashSet<string> StringMethods = ["Contains", "StartsWith", "EndsWith"];

    internal static QueryNode Encode(Expression expression, ParameterExpression parameter)
    {
        if (expression == parameter && ScalarTypes.IsScalar(parameter.Type)) return new("parameter");
        if (expression is MemberExpression member && member.Expression == parameter && member.Member is PropertyInfo)
            return new("member", member.Member.Name, ScalarTypes.Name(member.Type));
        if (expression is MemberExpression nested && nested.Expression is not null && IsScalarMember(nested.Expression.Type, nested.Member.Name))
            return new("scalar-member", nested.Member.Name, Left: Encode(nested.Expression, parameter));
        if (expression is ConstantExpression constant)
            return Constant(constant.Type, constant.Value);
        if (expression is MemberExpression captured && TryCapturedValue(captured, out var value))
            return Constant(captured.Type, value);
        if (expression is BinaryExpression binary && BinaryOperators.Contains(binary.NodeType))
            return new("binary", binary.NodeType.ToString(), Left: Encode(binary.Left, parameter), Right: Encode(binary.Right, parameter));
        if (expression is UnaryExpression unary && unary.NodeType == ExpressionType.Convert)
            return new("convert", Type: ScalarTypes.Name(unary.Type), Left: Encode(unary.Operand, parameter));
        if (expression is UnaryExpression not && not.NodeType == ExpressionType.Not)
            return new("not", Left: Encode(not.Operand, parameter));
        if (expression is MethodCallExpression call && call.Object?.Type == typeof(string) && call.Arguments.Count == 1 &&
            call.Arguments[0].Type == typeof(string) && StringMethods.Contains(call.Method.Name))
            return new("string", call.Method.Name, Left: Encode(call.Object, parameter), Right: Encode(call.Arguments[0], parameter));
        if (expression is MethodCallExpression membership && QueryMembershipExpressions.TryEncode(membership, parameter) is { } node)
            return node;
        throw new NotSupportedException($"Unsupported generic query expression: {expression.NodeType}");
    }

    private static bool IsScalarMember(Type parent, string? name) =>
        (Nullable.GetUnderlyingType(parent) is not null && name is "Value" or "HasValue") ||
        (parent == typeof(string) && name == "Length");

    private static QueryNode Constant(Type type, object? value) =>
        new("constant", Type: ScalarTypes.Name(type), Value: JsonSerializer.SerializeToElement(value, type));

    internal static bool TryCapturedValue(Expression expression, out object? value)
    {
        if (expression is ConstantExpression constant)
        {
            value = constant.Value;
            return true;
        }
        if (expression is MemberExpression member && member.Expression is not null && TryCapturedValue(member.Expression, out var target))
        {
            if (member.Member is FieldInfo field)
            {
                value = field.GetValue(target);
                return true;
            }
            if (member.Member is PropertyInfo property && property.GetIndexParameters().Length == 0)
            {
                value = property.GetValue(target);
                return true;
            }
        }
        value = null;
        return false;
    }

    internal static Expression Decode(QueryNode node, ParameterExpression parameter, IReadOnlySet<string> fields, int depth = 0)
    {
        if (depth > 24) throw new InvalidOperationException("Generic query expression is too deep");
        Expression Child(QueryNode? child) => Decode(child ?? throw new InvalidOperationException("Missing query operand"), parameter, fields, depth + 1);
        switch (node.Kind)
        {
            case "parameter" when ScalarTypes.IsScalar(parameter.Type): return parameter;
            case "member":
                if (node.Name is null || !fields.Contains(node.Name)) throw new InvalidOperationException("Unregistered query field");
                var property = parameter.Type.GetProperty(node.Name, BindingFlags.Public | BindingFlags.Instance);
                if (property is null || property.GetIndexParameters().Length != 0 || !ScalarTypes.IsScalar(property.PropertyType))
                    throw new InvalidOperationException("Invalid query field");
                if (node.Type is not null && node.Type != ScalarTypes.Name(property.PropertyType))
                    throw new InvalidOperationException("Query field type does not match the registered entity");
                return Expression.Property(parameter, property);
            case "scalar-member":
                var parent = Child(node.Left);
                if (!IsScalarMember(parent.Type, node.Name)) throw new InvalidOperationException("Unsupported scalar member");
                return Expression.Property(parent, node.Name!);
            case "in": return QueryMembershipExpressions.Decode(node, Child(node.Left));
            case "constant":
                var type = ScalarTypes.Resolve(node.Type);
                var constant = node.Value?.Deserialize(type);
                if (constant is null && type.IsValueType && Nullable.GetUnderlyingType(type) is null)
                    throw new InvalidOperationException("Invalid null query constant");
                return QueryParameter.Capture(type, constant);
            case "binary":
                if (!Enum.TryParse<ExpressionType>(node.Name, out var op) || !BinaryOperators.Contains(op))
                    throw new InvalidOperationException("Unsupported query operator");
                return Expression.MakeBinary(op, Child(node.Left), Child(node.Right));
            case "convert": return Expression.Convert(Child(node.Left), ScalarTypes.Resolve(node.Type));
            case "not": return Expression.Not(Child(node.Left));
            case "string":
                if (node.Name is null || !StringMethods.Contains(node.Name)) throw new InvalidOperationException("Unsupported string operation");
                return Expression.Call(Child(node.Left), typeof(string).GetMethod(node.Name, new[] { typeof(string) })!, Child(node.Right));
            default: throw new InvalidOperationException("Unsupported query expression");
        }
    }
}
