namespace In.Cqrs.Nats.Queries;

internal static class ScalarTypes
{
    private static readonly Dictionary<string, Type> Types = new()
    {
        ["bool"] = typeof(bool), ["string"] = typeof(string), ["byte"] = typeof(byte),
        ["sbyte"] = typeof(sbyte), ["short"] = typeof(short), ["ushort"] = typeof(ushort),
        ["int"] = typeof(int), ["uint"] = typeof(uint), ["long"] = typeof(long),
        ["ulong"] = typeof(ulong), ["float"] = typeof(float), ["double"] = typeof(double),
        ["decimal"] = typeof(decimal), ["guid"] = typeof(Guid), ["datetime"] = typeof(DateTime),
        ["datetimeoffset"] = typeof(DateTimeOffset), ["date"] = typeof(DateOnly), ["time"] = typeof(TimeOnly)
    };

    internal static bool IsScalar(Type type) => Types.ContainsValue(Nullable.GetUnderlyingType(type) ?? type);

    internal static string Name(Type type)
    {
        var underlying = Nullable.GetUnderlyingType(type);
        var name = Types.FirstOrDefault(pair => pair.Value == (underlying ?? type)).Key;
        if (name is null) throw new NotSupportedException($"Unsupported generic query scalar: {type.Name}");
        return underlying is null ? name : name + "?";
    }

    internal static Type Resolve(string? name)
    {
        if (name is not null && name.EndsWith('?') && Types.TryGetValue(name[..^1], out var nullable) && nullable.IsValueType)
            return typeof(Nullable<>).MakeGenericType(nullable);
        if (name is not null && Types.TryGetValue(name, out var type)) return type;
        throw new InvalidOperationException("Unknown generic query scalar type");
    }
}
