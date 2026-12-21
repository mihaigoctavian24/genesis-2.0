namespace Genesis.Api.Infrastructure.Persistence;

/// <summary>
/// The row-level-security and audit context of one unit of work. Public because the Public surfaces of the
/// modules expose it in their signatures (a public member with an internal type is CS0051 under warnings as errors).
/// </summary>
/// <param name="UserId">The acting user, or null for system work.</param>
/// <param name="FacultyIds">Faculties the actor may act in.</param>
/// <param name="Roles">Roles of the actor.</param>
/// <param name="Kind">Context kind: <c>api</c>, <c>system_job</c>, <c>override</c>, <c>apply_proposal</c>, <c>retention</c>.</param>
/// <param name="ProposalId">The proposal being applied, when the kind is <c>apply_proposal</c>.</param>
/// <param name="OverrideId">The override being applied, when the kind is <c>override</c>.</param>
/// <param name="RunId">The generation run, when work happens on behalf of one.</param>
/// <param name="OnBehalfOf">The user the actor acts for, if different from the actor.</param>
/// <param name="Channel">The channel the change came through (for example <c>api</c> or <c>worker</c>).</param>
/// <param name="ActorKind">The kind of actor: <c>user</c> or <c>system</c>.</param>
/// <param name="ContextRef">An opaque reference to the originating operation.</param>
public sealed record RlsContext(
    Guid? UserId,
    IReadOnlyList<Guid> FacultyIds,
    IReadOnlyList<string> Roles,
    string Kind,
    Guid? ProposalId = null,
    Guid? OverrideId = null,
    Guid? RunId = null,
    Guid? OnBehalfOf = null,
    string Channel = "api",
    string ActorKind = "user",
    Guid? ContextRef = null)
{
    /// <summary>No faculties and no roles: sees nothing through row-level security.</summary>
    public static RlsContext Empty { get; } = new(null, [], [], "api");
}
