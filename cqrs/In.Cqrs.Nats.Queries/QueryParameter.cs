using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;

namespace In.Cqrs.Nats.Queries;

internal static class QueryParameter
{
    private static readonly MethodInfo CaptureMethod = typeof(QueryParameter).GetMethod(nameof(CaptureValue), BindingFlags.NonPublic | BindingFlags.Static)!;
    private static readonly ConcurrentDictionary<Type, Func<object?, Expression>> Factories = new();

    internal static Expression Capture(Type type, object? value) =>
        Factories.GetOrAdd(type, static type => CaptureMethod.MakeGenericMethod(type).CreateDelegate<Func<object?, Expression>>())(value);

    private static Expression CaptureValue<T>(object? value)
    {
        var parameter = (T)value!;
        Expression<Func<T>> captured = () => parameter;
        return captured.Body;
    }
}
