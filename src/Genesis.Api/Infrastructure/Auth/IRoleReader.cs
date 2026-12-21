namespace Genesis.Api.Infrastructure.Auth;

/// <summary>
/// Looks up the application roles of a user by the token's <c>sub</c>. Roles are authorization data kept in the
/// database; they are never read from the token. Public so test hosts can supply their own reader.
/// </summary>
public interface IRoleReader
{
    Task<IReadOnlyList<string>> GetRolesAsync(Guid userId, CancellationToken ct);
}
