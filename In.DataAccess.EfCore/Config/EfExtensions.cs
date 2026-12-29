using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace In.DataAccess.EfCore.Config
{
    public static class EfExtensions
    {
        public static IQueryable<TEntity> IncludeAllRecursively<TEntity>(this IQueryable<TEntity> queryable,
            IModel model, int maxDepth = 8, HashSet<Type> ignoreTypes = null) where TEntity : class
        {
            var entity = model.FindEntityType(typeof(TEntity))
                ?? throw new InvalidOperationException($"Entity {typeof(TEntity).Name} is not mapped");
            var paths = new HashSet<IEntityType> { entity };
            return IncludePaths(queryable, GetPaths(entity, "", paths, maxDepth, ignoreTypes ?? new HashSet<Type>()));
        }

        private static IEnumerable<string> GetPaths(IEntityType entity, string prefix, HashSet<IEntityType> path,
            int remaining, HashSet<Type> ignored)
        {
            if (remaining <= 0) yield break;
            foreach (var navigation in entity.GetNavigations().Cast<INavigationBase>().Concat(entity.GetSkipNavigations()))
            {
                var target = navigation.TargetEntityType;
                if (ignored.Contains(target.ClrType)) continue;
                if (path.Contains(target) && prefix.Length > 0) continue;
                var name = prefix + navigation.Name;
                yield return name;
                if (!path.Add(target)) continue;
                foreach (var child in GetPaths(target, name + ".", path, remaining - 1, ignored))
                    yield return child;
                path.Remove(target);
            }
        }

        // Retain the reflection-based API for callers without metadata. Repeated types are always bounded.
        public static IQueryable<TEntity> IncludeAllRecursively<TEntity>(this IQueryable<TEntity> queryable,
            int maxDepth = 8, bool addSeenTypesToIgnoreList = true, HashSet<Type> ignoreTypes = null) where TEntity : class =>
            IncludePaths(queryable, GetLegacyPaths(typeof(TEntity), "", new HashSet<Type> { typeof(TEntity) },
                maxDepth, ignoreTypes ?? new HashSet<Type>()));

        private static IEnumerable<string> GetLegacyPaths(Type entity, string prefix, HashSet<Type> path,
            int remaining, HashSet<Type> ignored)
        {
            if (remaining <= 0) yield break;
            foreach (var property in entity.GetProperties().Where(p => p.GetMethod?.IsVirtual == true && p.GetIndexParameters().Length == 0))
            {
                var type = property.PropertyType;
                var collection = type.GetInterfaces().Append(type).FirstOrDefault(t => t.IsGenericType &&
                    t.GetGenericTypeDefinition() == typeof(IEnumerable<>));
                var target = collection?.GetGenericArguments()[0] ?? type;
                if (!target.IsClass || target == typeof(string) || ignored.Contains(target) || (path.Contains(target) && prefix.Length > 0)) continue;
                var name = prefix + property.Name;
                yield return name;
                if (!path.Add(target)) continue;
                foreach (var child in GetLegacyPaths(target, name + ".", path, remaining - 1, ignored))
                    yield return child;
                path.Remove(target);
            }
        }

        private static IQueryable<TEntity> IncludePaths<TEntity>(IQueryable<TEntity> queryable, IEnumerable<string> paths)
            where TEntity : class
        {
            foreach (var path in paths) queryable = queryable.Include(path);
            return queryable;
        }
    }
}
