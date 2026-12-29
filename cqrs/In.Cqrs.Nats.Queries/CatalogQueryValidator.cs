namespace In.Cqrs.Nats.Queries;

internal sealed class CatalogQueryValidator(CatalogDefinition definition)
{
    private readonly Dictionary<string, CatalogEntity> entities = definition.Entities.ToDictionary(entity => entity.Name, StringComparer.Ordinal);

    internal void Validate(GenericQueryRequest request)
    {
        CatalogEntity Entity(string name) => entities.TryGetValue(name, out var entity)
            ? entity : throw new InvalidOperationException("Entity is not exposed by the NATS query catalog: " + name);

        var source = Entity(request.Entity);
        foreach (var step in request.Steps)
        {
            switch (step)
            {
                case QueryFilter filter: ValidateFields(source, filter.Predicate); break;
                case QueryOrder order: ValidateFields(source, order.Key); break;
                case QueryNavigation navigation:
                    var target = Entity(navigation.Target);
                    if (!source.Navigations.Any(n => n.Path == navigation.Path && n.Target == target.Name))
                    {
                        var current = source;
                        if (!definition.ComposeNavigations) throw new InvalidOperationException("Navigation is not exposed by the NATS query catalog");
                        foreach (var part in navigation.Path.Split('.'))
                        {
                            var link = current.Navigations.SingleOrDefault(n => n.Path == part)
                                ?? throw new InvalidOperationException("Navigation is not exposed by the NATS query catalog");
                            current = Entity(link.Target);
                        }
                        if (!target.DerivedEntities.Contains(current.Name)) throw new InvalidOperationException("Invalid query navigation target");
                    }
                    source = target;
                    break;
                case QueryDerivedType derived:
                    if (!source.DerivedEntities.Contains(derived.Target)) throw new InvalidOperationException("Derived entity is not exposed by the NATS query catalog");
                    source = Entity(derived.Target);
                    break;
            }
        }
        if (request.Projection is { } projection)
        {
            if (projection.Kind != "scalar" && !source.Projections.Any(registered => registered.Name == projection.Type))
                throw new InvalidOperationException("Projection is not exposed by the NATS query catalog: " + projection.Type);
            foreach (var value in projection.Values) ValidateFields(source, value);
        }
        else
        {
            if (!source.AllowEntityResults && request.Operation is not ("count" or "sum" or "average"))
                throw new InvalidOperationException("Entity results are not exposed by the NATS query catalog");
            if (request.Selector is { } selector) ValidateFields(source, selector);
        }
        if (request.Operation == "page" && request.PageSize > definition.MaxPageSize)
            throw new ArgumentOutOfRangeException(nameof(request), "Page size exceeds the NATS query catalog limit");
    }

    private static void ValidateFields(CatalogEntity source, QueryNode node)
    {
        if (node.Kind == "member")
        {
            var field = source.Fields.FirstOrDefault(value => value.Name == node.Name)
                ?? throw new InvalidOperationException("Property is not exposed by the NATS query catalog: " + node.Name);
            if (node.Type is not null && node.Type != field.Type)
                throw new InvalidOperationException("Property type differs from the NATS query catalog: " + node.Name);
        }
        if (node.Left is { } left) ValidateFields(source, left);
        if (node.Right is { } right) ValidateFields(source, right);
    }
}
