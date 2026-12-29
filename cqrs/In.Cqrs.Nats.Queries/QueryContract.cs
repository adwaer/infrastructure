using System.Text.Json;
using System.Text.Json.Serialization;

namespace In.Cqrs.Nats.Queries;

internal sealed record QueryNode(string Kind, string? Name = null, string? Type = null,
    JsonElement? Value = null, QueryNode? Left = null, QueryNode? Right = null);

[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(QueryFilter), "where")]
[JsonDerivedType(typeof(QueryOrder), "order")]
[JsonDerivedType(typeof(QueryNavigation), "switch")]
[JsonDerivedType(typeof(QueryDerivedType), "ofType")]
internal abstract record QueryStep;

internal sealed record QueryFilter(QueryNode Predicate) : QueryStep;
internal sealed record QueryOrder(QueryNode Key, bool Descending, bool ThenBy) : QueryStep;
internal sealed record QueryNavigation(string Target, string Path) : QueryStep;
internal sealed record QueryDerivedType(string Target) : QueryStep;
internal sealed record QueryProjection(string Kind, string Type, QueryNode[] Values, string[]? Members = null);
internal sealed record GenericQueryRequest(string Entity, QueryStep[] Steps,
    QueryProjection? Projection, string Operation, int Page = 1, int PageSize = 20, QueryNode? Selector = null, string? CatalogVersion = null)
    : IQuery<GenericQueryReply>;
internal sealed record GenericQueryReply(JsonElement Value, int TotalCount = 0, bool CatalogChanged = false);
