namespace Genesis.Api.Infrastructure.Persistence;

/// <summary>Supplies the context of the current operation.</summary>
internal interface IRlsContextProvider
{
    RlsContext Current { get; }
}
