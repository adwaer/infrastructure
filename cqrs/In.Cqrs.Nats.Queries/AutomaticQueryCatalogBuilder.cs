using System.Linq.Expressions;
using System.Reflection;
using In.DataAccess.Metadata;
using In.DataMapping.Metadata;

namespace In.Cqrs.Nats.Queries;

internal static class AutomaticQueryCatalogBuilder
{
    internal static GenericQueryCatalog Build(IEntityMetadataProvider entities,
        IEnumerable<IProjectionMetadataProvider> projections, GenericQueryDiscoveryOptions options)
    {
        var catalog = new GenericQueryCatalog(options.MaxPageSize) { ComposeNavigations = true };
        var allEntities = entities.GetEntities();
        var model = allEntities.Where(entity => options.IncludesEntity(entity.EntityType)).ToDictionary(entity => entity.EntityType);
        foreach (var entity in model.Values)
        {
            var fields = entity.Properties.Where(name => options.IncludesProperty(entity.EntityType, name) &&
                entity.EntityType.GetProperty(name) is { } property && ScalarTypes.IsScalar(property.PropertyType)).ToArray();
            var raw = options.AllowsEntityResults(entity.EntityType);
            if (raw && (!CanReturnEntity(entity.EntityType, fields) || allEntities.Any(other => other.EntityType != entity.EntityType && entity.EntityType.IsAssignableFrom(other.EntityType))))
                throw new InvalidOperationException($"Entity results require only allowed scalar properties: {entity.EntityType.Name}");
            catalog.AddEntity(entity.EntityType, QueryTypeAlias.For(entity.EntityType), raw, fields);
        }
        foreach (var entity in model.Values)
        {
            foreach (var navigation in entity.Navigations.Where(n => model.ContainsKey(n.TargetType) && options.IncludesNavigation(entity.EntityType, n.PropertyName)))
            {
                var parameter = Expression.Parameter(entity.EntityType, "entity");
                Expression body = Expression.Property(parameter, navigation.PropertyName);
                if (!navigation.TargetType.IsAssignableFrom(body.Type)) continue;
                if (body.Type != navigation.TargetType) body = Expression.Convert(body, navigation.TargetType);
                catalog.AddNavigation(entity.EntityType, navigation.TargetType, Expression.Lambda(body, parameter));
            }
        }
        foreach (var mappings in projections.SelectMany(provider => provider.GetProjections()).GroupBy(map => (map.SourceType, map.DestinationType)))
        {
            var (entity, result) = mappings.Key;
            if (!model.ContainsKey(entity) || !options.IncludesProjection(entity, result)) continue;
            var source = catalog.Get(entity);
            if (mappings.All(mapping => mapping.SourcePaths.All(path => IsAllowedPath(source, path, false)) &&
                mapping.NavigationChecks.All(path => IsAllowedPath(source, path, true))))
                source.AddProjection(result, QueryTypeAlias.For(result));
        }
        return catalog;
    }

    private static bool CanReturnEntity(Type entity, string[] fields) => entity.GetProperties(BindingFlags.Public | BindingFlags.Instance)
        .Where(property => property.GetMethod?.IsPublic == true && property.GetIndexParameters().Length == 0)
        .All(property => fields.Contains(property.Name) && ScalarTypes.IsScalar(property.PropertyType));

    private static bool IsAllowedPath(QuerySourceRegistration source, string path, bool allowNavigationEnd)
    {
        var parts = path.Split('.');
        for (var index = 0; index < parts.Length; index++)
        {
            if (source.Fields.Contains(parts[index])) return true;
            var navigation = source.Navigations.FirstOrDefault(value => value.Path == parts[index]);
            if (navigation is null) return false;
            source = navigation.Target;
        }
        // Returning a navigation entity wholesale would bypass its allowed scalar fields.
        return allowNavigationEnd;
    }
}
