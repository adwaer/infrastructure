using System.Security.Cryptography;
using System.Text.Json;

namespace In.Cqrs.Nats.Queries;

internal sealed record CatalogNavigation(string Path, string Target);
internal sealed record CatalogField(string Name, string Type);
internal sealed record CatalogProjection(string Name, CatalogField[] Fields);
internal sealed record CatalogEntity(string Name, bool AllowEntityResults, CatalogField[] Fields, CatalogProjection[] Projections,
    CatalogNavigation[] Navigations, string[] DerivedEntities);
internal sealed record CatalogDefinition(int MaxPageSize, bool ComposeNavigations, CatalogEntity[] Entities);
internal sealed record QueryCatalogSnapshot(string Version, CatalogDefinition Definition)
{
    internal static QueryCatalogSnapshot Create(GenericQueryCatalog catalog)
    {
        var sources = catalog.Sources.OrderBy(source => source.Name, StringComparer.Ordinal).ToArray();
        var definition = new CatalogDefinition(catalog.MaxPageSize, catalog.ComposeNavigations, sources.Select(source =>
            new CatalogEntity(source.Name, source.AllowEntityResults, source.Fields.Order(StringComparer.Ordinal)
                    .Select(field => new CatalogField(field, ScalarTypes.Name(source.EntityType.GetProperty(field)!.PropertyType))).ToArray(),
                source.Projections.OrderBy(pair => pair.Value, StringComparer.Ordinal).Select(pair => new CatalogProjection(pair.Value,
                    pair.Key.GetProperties().Where(property => property.GetMethod?.IsPublic == true && property.GetIndexParameters().Length == 0)
                        .OrderBy(property => property.Name, StringComparer.Ordinal)
                        .Select(property => new CatalogField(property.Name, QueryTypeAlias.For(property.PropertyType))).ToArray())).ToArray(),
                source.Navigations.Select(n => new CatalogNavigation(n.Path, n.Target.Name))
                    .OrderBy(n => n.Path, StringComparer.Ordinal).ThenBy(n => n.Target, StringComparer.Ordinal).ToArray(),
                sources.Where(other => source.EntityType.IsAssignableFrom(other.EntityType)).Select(other => other.Name).ToArray())).ToArray());
        var version = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(definition)));
        return new QueryCatalogSnapshot(version, definition);
    }
}

internal sealed record GetQueryCatalog : IQuery<QueryCatalogSnapshot>;

internal sealed class GetQueryCatalogHandler(QueryCatalogSnapshot snapshot) : IQueryHandler<GetQueryCatalog, QueryCatalogSnapshot>
{
    public Task<QueryCatalogSnapshot> HandleAsync(GetQueryCatalog request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(snapshot);
    }
}
