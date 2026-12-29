namespace In.Cqrs.Nats.Queries;

internal abstract class QuerySourceRegistration(string name, bool allowEntityResults, string[] fields, int maxPageSize)
{
    internal abstract Type EntityType { get; }
    internal string Name { get; } = name;
    internal int MaxPageSize { get; } = maxPageSize;
    internal bool AllowEntityResults { get; } = allowEntityResults;
    internal IReadOnlySet<string> Fields { get; } = fields.ToHashSet(StringComparer.Ordinal);
    private readonly Dictionary<(string Path, string Target), QueryNavigationRegistration> _navigations = new();
    private readonly Dictionary<Type, string> _projectionNames = new();
    private readonly Dictionary<string, Type> _projectionTypes = new(StringComparer.Ordinal);

    internal IEnumerable<QueryNavigationRegistration> Navigations => _navigations.Values;
    internal IEnumerable<KeyValuePair<Type, string>> Projections => _projectionNames;

    internal QueryNavigationRegistration? FindNavigation(string path, QuerySourceRegistration target) =>
        _navigations.GetValueOrDefault((path, target.Name));

    internal void AddNavigation(QueryNavigationRegistration navigation)
    {
        if (!_navigations.TryAdd((navigation.Path, navigation.Target.Name), navigation))
            throw new InvalidOperationException("Generic query navigation is already registered");
    }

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

    internal abstract object CreateBuilder(IServiceProvider services);
    internal abstract object ApplyFilter(object builder, QueryFilter filter);
    internal abstract object ApplyOrder(object builder, QueryOrder order);
    internal abstract object ApplyDerivedType(object builder, QuerySourceRegistration target);
    internal abstract Task<GenericQueryReply> ExecuteAsync(object builder, GenericQueryRequest request, CancellationToken cancellationToken);
}
