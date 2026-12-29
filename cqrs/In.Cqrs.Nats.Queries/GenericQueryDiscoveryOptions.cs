using System.Linq.Expressions;
using In.DataAccess.Entity.Abstract;

namespace In.Cqrs.Nats.Queries;

/// <summary>Worker-side exposure rules and API-side catalog cache settings.</summary>
public sealed class GenericQueryDiscoveryOptions
{
    public int MaxPageSize { get; set; } = 1000;
    public TimeSpan CatalogCacheDuration { get; set; } = TimeSpan.FromMinutes(5);

    private readonly HashSet<Type> excludedEntities = new();
    private readonly HashSet<(Type Entity, string Property)> excludedProperties = new();
    private readonly HashSet<(Type Entity, string Path)> excludedNavigations = new();
    private readonly HashSet<(Type Entity, Type Projection)> excludedProjections = new();
    private readonly HashSet<Type> entityResults = new();

    public GenericQueryDiscoveryOptions ExcludeEntity<TEntity>() where TEntity : class, IHasKey
    {
        excludedEntities.Add(typeof(TEntity));
        return this;
    }

    public GenericQueryDiscoveryOptions ExcludeProperty<TEntity>(Expression<Func<TEntity, object?>> selector)
        where TEntity : class, IHasKey
    {
        var path = QueryNavigationRegistration.GetPath(selector, allowBoxing: true);
        if (path.Contains('.')) throw new ArgumentException("Select a property on its declaring entity", nameof(selector));
        excludedProperties.Add((typeof(TEntity), path));
        return this;
    }

    public GenericQueryDiscoveryOptions ExcludeNavigation<TEntity>(Expression<Func<TEntity, object?>> selector)
        where TEntity : class, IHasKey
    {
        var path = QueryNavigationRegistration.GetPath(selector, allowBoxing: true);
        if (path.Contains('.')) throw new ArgumentException("Exclude a navigation on its declaring entity", nameof(selector));
        excludedNavigations.Add((typeof(TEntity), path));
        return this;
    }

    public GenericQueryDiscoveryOptions ExcludeProjection<TEntity, TResult>() where TEntity : class, IHasKey
    {
        excludedProjections.Add((typeof(TEntity), typeof(TResult)));
        return this;
    }

    /// <summary>Opt in to returning an entire scalar-only entity with no excluded serializable properties.</summary>
    public GenericQueryDiscoveryOptions AllowEntityResults<TEntity>() where TEntity : class, IHasKey
    {
        entityResults.Add(typeof(TEntity));
        return this;
    }

    internal bool IncludesEntity(Type entity) => !excludedEntities.Any(type => type.IsAssignableFrom(entity));
    internal bool IncludesProperty(Type entity, string property) => !excludedProperties.Any(rule =>
        rule.Entity.IsAssignableFrom(entity) && rule.Property == property);
    internal bool IncludesNavigation(Type entity, string path) => IncludesProperty(entity, path) &&
        !excludedNavigations.Any(rule => rule.Entity.IsAssignableFrom(entity) && rule.Path == path);
    internal bool IncludesProjection(Type entity, Type result) => !excludedProjections.Any(rule =>
        rule.Entity.IsAssignableFrom(entity) && rule.Projection == result);
    internal bool AllowsEntityResults(Type entity) => entityResults.Contains(entity);
    internal void Validate()
    {
        if (MaxPageSize < 1) throw new ArgumentOutOfRangeException(nameof(MaxPageSize));
        if (CatalogCacheDuration <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(CatalogCacheDuration));
    }
}
