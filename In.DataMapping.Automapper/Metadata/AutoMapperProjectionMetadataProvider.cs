using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using AutoMapper;
using AutoMapper.Internal;
using AutoMapper.QueryableExtensions;
using In.DataMapping.Metadata;
using Microsoft.Extensions.Logging;

namespace In.DataMapping.Automapper.Metadata
{
    internal sealed class AutoMapperProjectionMetadataProvider(IConfigurationProvider configuration, ILogger<AutoMapperProjectionMetadataProvider> logger) : IProjectionMetadataProvider
    {
        public IReadOnlyCollection<ProjectionMetadata> GetProjections()
        {
            var projections = new List<ProjectionMetadata>();
            foreach (var map in configuration.Internal().GetAllTypeMaps())
            {
                if (map.SourceType.ContainsGenericParameters || map.DestinationType.ContainsGenericParameters ||
                    !map.DestinationType.IsClass || map.DestinationType.IsAbstract) continue;
                try
                {
                    // Build the same ProjectTo expression that EF would translate, without accessing any data.
                    var source = Array.CreateInstance(map.SourceType, 0).AsQueryable();
                    var projected = source.ProjectTo(map.DestinationType, configuration);
                    if (projected.Expression is not MethodCallExpression call || call.Method.Name != nameof(Queryable.Select) ||
                        call.Arguments[0] != source.Expression || call.Arguments[1] is not UnaryExpression { Operand: LambdaExpression selector })
                    {
                        logger.LogDebug("Skipping projection {Source} -> {Destination}: unsupported query shape", map.SourceType.Name, map.DestinationType.Name);
                        continue;
                    }
                    var visitor = new ProjectionSourcePaths(selector.Parameters[0]);
                    visitor.Visit(selector.Body);
                    if (visitor.IsSupported)
                        projections.Add(new ProjectionMetadata(map.SourceType, map.DestinationType, visitor.Paths.ToArray(), visitor.NavigationChecks.ToArray()));
                    else
                        logger.LogDebug("Skipping projection {Source} -> {Destination}: dependencies cannot be determined", map.SourceType.Name, map.DestinationType.Name);
                }
                catch (Exception exception) when (exception is AutoMapperMappingException or AutoMapperConfigurationException or ArgumentException or InvalidOperationException or NotSupportedException)
                {
                    // Runtime-only maps and non-queryable projections are outside this metadata contract.
                    logger.LogDebug("Skipping projection {Source} -> {Destination}: {ExceptionType}", map.SourceType.Name, map.DestinationType.Name, exception.GetType().Name);
                }
            }
            return projections;
        }
    }
}
