namespace Genesis.Api.Infrastructure.Persistence;

/// <summary>
/// Supplies the context of the current operation. The API host registers no default: the request-scoped provider comes
/// with the first endpoint that writes. A host that runs system work registers <see cref="SystemRlsContextProvider"/>
/// with <c>TryAddSingleton</c>, so a more specific provider registered first wins.
/// </summary>
internal interface IRlsContextProvider
{
    RlsContext Current { get; }
}
