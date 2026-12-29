using System.Collections.Generic;
using System.Linq;
using In.DataAccess.Entity.Abstract;
using In.DataAccess.Metadata;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace In.DataAccess.EfCore.Metadata
{
    internal sealed class EfEntityMetadataProvider(DbContext context) : IEntityMetadataProvider
    {
        public IReadOnlyCollection<EntityMetadata> GetEntities()
        {
            return context.Model.GetEntityTypes()
                .Where(entity => !entity.IsOwned() && !entity.HasSharedClrType && entity.FindPrimaryKey() != null &&
                    entity.ClrType.IsClass && typeof(IHasKey).IsAssignableFrom(entity.ClrType))
                .Select(entity => new EntityMetadata(entity.ClrType,
                    entity.GetProperties().Where(property => property.PropertyInfo?.GetMethod?.IsPublic == true &&
                        property.PropertyInfo.GetIndexParameters().Length == 0).Select(property => property.Name).ToArray(),
                    entity.GetNavigations().Where(navigation => !navigation.IsCollection &&
                        navigation.PropertyInfo?.GetMethod?.IsPublic == true && !navigation.TargetEntityType.IsOwned())
                        .Select(navigation => new EntityNavigationMetadata(navigation.Name, navigation.TargetEntityType.ClrType)).ToArray()))
                .ToArray();
        }
    }
}
