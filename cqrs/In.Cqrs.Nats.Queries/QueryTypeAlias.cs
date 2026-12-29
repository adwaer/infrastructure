namespace In.Cqrs.Nats.Queries;

internal static class QueryTypeAlias
{
    internal static string For(Type type)
    {
        if (type.IsArray) return For(type.GetElementType()!) + "[]";
        var definition = type.IsGenericType ? type.GetGenericTypeDefinition() : type;
        var alias = $"{definition.Assembly.GetName().Name}:{definition.FullName ?? definition.Name}";
        return type.IsGenericType ? $"{alias}[{string.Join(",", type.GetGenericArguments().Select(For))}]" : alias;
    }
}
