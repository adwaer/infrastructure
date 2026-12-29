using System;
using System.Collections.Generic;

namespace In.DataMapping.Metadata
{
    public interface IProjectionMetadataProvider
    {
        IReadOnlyCollection<ProjectionMetadata> GetProjections();
    }

    /// <summary>Source paths read by a queryable projection whose dependencies can be determined.</summary>
    public sealed record ProjectionMetadata(Type SourceType, Type DestinationType, IReadOnlyCollection<string> SourcePaths, IReadOnlyCollection<string> NavigationChecks);
}
