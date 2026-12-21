namespace Genesis.Api.Infrastructure.Persistence;

/// <summary>The context of work that no user request triggers: system jobs. Every access is a new operation with its own reference.</summary>
internal sealed class SystemRlsContextProvider : IRlsContextProvider
{
    public RlsContext Current =>
        RlsContext.Empty with { Kind = "system_job", Channel = "system", ActorKind = "system", ContextRef = Guid.CreateVersion7() };
}
