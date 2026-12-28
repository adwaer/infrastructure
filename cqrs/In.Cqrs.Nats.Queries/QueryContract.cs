using System.Text.Json;

namespace In.Cqrs.Nats.Queries;

internal sealed record QueryNode(string Kind, string? Name = null, string? Type = null,
    JsonElement? Value = null, QueryNode? Left = null, QueryNode? Right = null);

internal sealed record QueryOrder(QueryNode Key, bool Descending, bool ThenBy);
internal sealed record QueryProjection(string Kind, string Type, QueryNode[] Values, string[]? Members = null);
internal sealed record GenericQueryRequest(string Entity, QueryNode[] Filters, QueryOrder[] Orders,
    QueryProjection? Projection, string Operation, int Page = 1, int PageSize = 20, QueryNode? Selector = null)
    : IQuery<GenericQueryReply>;
internal sealed record GenericQueryReply(JsonElement Value, int TotalCount = 0);
