namespace In.Cqrs.Nats.Queries;

internal abstract class QuerySourceRegistration(string name, bool allowEntityResults, string[] fields, int maxPageSize)
{
    internal string Name { get; } = name;
    internal int MaxPageSize { get; } = maxPageSize;
    internal bool AllowEntityResults { get; } = allowEntityResults;
    internal IReadOnlySet<string> Fields { get; } = fields.ToHashSet(StringComparer.Ordinal);
    private readonly Dictionary<Type, string> _projectionNames = new();
    private readonly Dictionary<string, Type> _projectionTypes = new(StringComparer.Ordinal);

    internal void AddProjection(Type result, string alias)
    {
        if (_projectionNames.ContainsKey(result) || _projectionTypes.ContainsKey(alias))
            throw new InvalidOperationException("Generic query projection is already registered");
        _projectionNames.Add(result, alias);
        _projectionTypes.Add(alias, result);
    }

    internal string ProjectionName(Type type) => _projectionNames.TryGetValue(type, out var alias)
        ? alias : throw new InvalidOperationException($"Unregistered generic query projection: {type.Name}");
    internal Type ProjectionType(string? alias) => alias is not null && _projectionTypes.TryGetValue(alias, out var type)
        ? type : throw new InvalidOperationException("Unregistered generic query projection");

    internal abstract Task<GenericQueryReply> ExecuteAsync(IServiceProvider services, GenericQueryRequest request, CancellationToken cancellationToken);
}
