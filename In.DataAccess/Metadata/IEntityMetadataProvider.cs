using System;
using System.Collections.Generic;

namespace In.DataAccess.Metadata
{
    public interface IEntityMetadataProvider
    {
        IReadOnlyCollection<EntityMetadata> GetEntities();
    }

    public sealed record EntityMetadata(Type EntityType, IReadOnlyCollection<string> Properties,
        IReadOnlyCollection<EntityNavigationMetadata> Navigations);

    public sealed record EntityNavigationMetadata(string PropertyName, Type TargetType);
}
