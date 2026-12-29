using System.Linq.Expressions;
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
    internal bool ComposeNavigations { get; init; }
    internal IEnumerable<QuerySourceRegistration> Sources => byName.Values;
    private bool frozen;
    internal GenericQueryCatalog Freeze()
    {
        frozen = true;
        return this;
    }

    private void EnsureMutable()
    {
        if (frozen) throw new InvalidOperationException("The generic query catalog is already registered");
    }

    private readonly Dictionary<string, QuerySourceRegistration> byName = new(StringComparer.Ordinal);
    private readonly Dictionary<Type, QuerySourceRegistration> byType = new();

    public GenericQueryCatalog AddEntity<TEntity>(string name, bool allowEntityResults, params string[] fields)
        where TEntity : class, IHasKey => AddEntity(typeof(TEntity), name, allowEntityResults, fields);

    internal GenericQueryCatalog AddEntity(Type entity, string name, bool allowEntityResults, string[] fields)
    {
        EnsureMutable();
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (byName.ContainsKey(name) || byType.ContainsKey(entity))
            throw new InvalidOperationException("Generic query entity is already registered");
        var source = (QuerySourceRegistration)Activator.CreateInstance(typeof(QuerySource<>).MakeGenericType(entity),
            name, allowEntityResults, fields, MaxPageSize)!;
        byName.Add(name, source);
        byType.Add(entity, source);
        return this;
    }

    public GenericQueryCatalog AddProjection<TEntity, TResult>(string name) where TEntity : class, IHasKey
    {
        EnsureMutable();
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Get(typeof(TEntity)).AddProjection(typeof(TResult), name);
        return this;
    }

    /// <summary>Allow a specific reference navigation or property path between two registered entities.</summary>
    public GenericQueryCatalog AddNavigation<TEntity, TTarget>(Expression<Func<TEntity, TTarget>> selector)
        where TEntity : class, IHasKey where TTarget : class, IHasKey
    {
        EnsureMutable();
        ArgumentNullException.ThrowIfNull(selector);
        var source = Get(typeof(TEntity));
        var target = Get(typeof(TTarget));
        var path = QueryNavigationRegistration.GetPath(selector);
        source.AddNavigation(new QueryNavigationRegistration<TEntity, TTarget>(path, target, selector));
        return this;
    }

    internal void AddNavigation(Type entity, Type target, LambdaExpression selector)
    {
        EnsureMutable();
        var source = Get(entity);
        source.AddNavigation(QueryNavigationRegistration.Create(source, Get(target), selector));
    }

    internal QueryNavigationRegistration Navigation(QuerySourceRegistration source, string path, QuerySourceRegistration target)
    {
        var direct = source.FindNavigation(path, target);
        if (direct is not null) return direct;
        if (!ComposeNavigations) throw new InvalidOperationException("Unregistered generic query navigation");

        var parameter = Expression.Parameter(source.EntityType, "entity");
        Expression body = parameter;
        var current = source;
        var parts = path.Split('.');
        if (parts.Length > 64) throw new InvalidOperationException("Generic query navigation is too deep");
        foreach (var part in parts)
        {
            var property = current.EntityType.GetProperty(part);
            if (property is null) throw new InvalidOperationException("Unregistered generic query navigation");
            var navigation = current.Navigations.SingleOrDefault(value => value.Path == part)
                ?? throw new InvalidOperationException("Unregistered generic query navigation");
            body = Expression.Property(body, property);
            current = navigation.Target;
            if (body.Type != current.EntityType) body = Expression.Convert(body, current.EntityType);
        }
        if (!target.EntityType.IsAssignableFrom(current.EntityType)) throw new InvalidOperationException("Invalid generic query navigation target");
        if (body.Type != target.EntityType) body = Expression.Convert(body, target.EntityType);
        return QueryNavigationRegistration.Create(source, target, Expression.Lambda(body, parameter));
    }

    internal QuerySourceRegistration Get(Type entity) => byType.TryGetValue(entity, out var source)
        ? source : throw new InvalidOperationException($"Unregistered generic query entity: {entity.Name}");
    internal QuerySourceRegistration Get(string? entity) => entity is not null && byName.TryGetValue(entity, out var source)
        ? source : throw new InvalidOperationException("Unregistered generic query entity");
}

