namespace Genesis.Api.Infrastructure.Persistence;

/// <summary>The context of work that no user request triggers: system jobs.</summary>
internal sealed class SystemRlsContextProvider : IRlsContextProvider
{
    public RlsContext Current { get; } = RlsContext.Empty with { Kind = "system_job", Channel = "system", ActorKind = "system" };
}
