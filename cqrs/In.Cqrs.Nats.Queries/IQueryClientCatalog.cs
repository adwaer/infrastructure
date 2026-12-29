namespace In.Cqrs.Nats.Queries;

internal interface IQueryClientCatalog
{
    int MaxPageSize { get; }
    string EntityName(Type entity);
    string ProjectionName(Type entity, Type result);
    void ValidateNavigation(Type entity, Type target, string path);
    Task<GenericQueryReply> ExecuteAsync(IRequestDispatcher dispatcher, GenericQueryRequest request, CancellationToken cancellationToken = default);
}

internal sealed class ManualQueryClientCatalog(GenericQueryCatalog catalog) : IQueryClientCatalog
{
    public int MaxPageSize => catalog.MaxPageSize;
    public string EntityName(Type entity) => catalog.Get(entity).Name;
    public string ProjectionName(Type entity, Type result) => catalog.Get(entity).ProjectionName(result);
    public void ValidateNavigation(Type entity, Type target, string path) => catalog.Navigation(catalog.Get(entity), path, catalog.Get(target));
    public Task<GenericQueryReply> ExecuteAsync(IRequestDispatcher dispatcher, GenericQueryRequest request, CancellationToken cancellationToken = default) => dispatcher.AskAsync(request, cancellationToken);
}
