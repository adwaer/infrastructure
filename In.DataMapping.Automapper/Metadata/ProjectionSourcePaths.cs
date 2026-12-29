using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;

namespace In.DataMapping.Automapper.Metadata
{
    internal sealed class ProjectionSourcePaths(ParameterExpression source) : ExpressionVisitor
    {
        internal HashSet<string> Paths { get; } = new();
        internal HashSet<string> NavigationChecks { get; } = new();
        internal bool IsSupported { get; private set; } = true;

        protected override Expression VisitMember(MemberExpression node)
        {
            var path = GetPath(node);
            if (path == null) return base.VisitMember(node);
            Paths.Add(path);
            return node;
        }

        protected override Expression VisitBinary(BinaryExpression node)
        {
            // AutoMapper may test a reference navigation for null before projecting its scalar fields.
            if (node.NodeType is ExpressionType.Equal or ExpressionType.NotEqual)
            {
                var operand = node.Right is ConstantExpression { Value: null } ? node.Left :
                    node.Left is ConstantExpression { Value: null } ? node.Right : null;
                if (operand is MemberExpression member && !member.Type.IsValueType && GetPath(member) is { } path)
                {
                    NavigationChecks.Add(path);
                    return node;
                }
            }
            return base.VisitBinary(node);
        }

        private string GetPath(MemberExpression node)
        {
            var parts = new Stack<string>();
            Expression current = node;
            while (current is MemberExpression member && member.Member is PropertyInfo)
            {
                parts.Push(member.Member.Name);
                current = member.Expression;
            }
            return current == source ? string.Join('.', parts) : null;
        }

        protected override Expression VisitParameter(ParameterExpression node)
        {
            // A complete entity passed to a constructor/method or returned from the map can expose more than its scalar fields.
            if (node == source) IsSupported = false;
            return node;
        }

        protected override Expression VisitLambda<T>(Expression<T> node)
        {
            // Nested collection lambdas have dependencies that cannot be represented by a simple source path.
            IsSupported = false;
            return node;
        }
    }
}
