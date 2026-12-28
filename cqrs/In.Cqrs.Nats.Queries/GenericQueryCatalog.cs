using In.DataAccess.Entity.Abstract;

namespace In.Cqrs.Nats.Queries;

/// <summary>Explicit queryable entities and result types shared by the API and worker.</summary>
public sealed class GenericQueryCatalog
{
    public GenericQueryCatalog(int maxPageSize = 1000)
    {
        if (maxPageSize < 1) throw new ArgumentOutOfRangeException(nameof(maxPageSize));
        MaxPageSize = maxPageSize;
    }

    public int MaxPageSize { get; }
    private readonly Dictionary<string, QuerySourceRegistration> byName = new(StringComparer.Ordinal);
    private readonly Dictionary<Type, QuerySourceRegistration> byType = new();

    public GenericQueryCatalog AddEntity<TEntity>(string name, bool allowEntityResults, params string[] fields)
        where TEntity : class, IHasKey
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var source = new QuerySource<TEntity>(name, allowEntityResults, fields, MaxPageSize);
        if (byName.ContainsKey(name) || byType.ContainsKey(typeof(TEntity)))
            throw new InvalidOperationException("Generic query entity is already registered");
        byName.Add(name, source);
        byType.Add(typeof(TEntity), source);
        return this;
    }

    public GenericQueryCatalog AddProjection<TEntity, TResult>(string name) where TEntity : class, IHasKey
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Get(typeof(TEntity)).AddProjection(typeof(TResult), name);
        return this;
    }

    internal QuerySourceRegistration Get(Type entity) => byType.TryGetValue(entity, out var source)
        ? source : throw new InvalidOperationException($"Unregistered generic query entity: {entity.Name}");
    internal QuerySourceRegistration Get(string entity) => entity is not null && byName.TryGetValue(entity, out var source)
        ? source : throw new InvalidOperationException("Unregistered generic query entity");
}

