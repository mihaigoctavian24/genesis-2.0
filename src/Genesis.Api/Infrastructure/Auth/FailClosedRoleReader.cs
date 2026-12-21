namespace Genesis.Api.Infrastructure.Auth;

/// <summary>The production reader until the identity module owns role assignments: nobody holds a role, so role-gated writes are denied.</summary>
internal sealed class FailClosedRoleReader : IRoleReader
{
    public Task<IReadOnlyList<string>> GetRolesAsync(Guid userId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<string>>([]);
}
