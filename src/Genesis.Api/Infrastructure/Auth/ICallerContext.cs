using Genesis.Api.Infrastructure.Persistence;

namespace Genesis.Api.Infrastructure.Auth;

/// <summary>The one surface services and endpoints use to learn who is calling.</summary>
internal interface ICallerContext
{
    /// <summary>The <c>sub</c> claim of the caller.</summary>
    /// <exception cref="InvalidOperationException">No usable <c>sub</c>; unreachable behind the fallback policy.</exception>
    Guid UserId { get; }

    /// <summary>The request's row-level-security context; roles are read once per request.</summary>
    Task<RlsContext> GetRlsContextAsync(CancellationToken ct);

    /// <summary>Whether the caller holds at least one of <paramref name="roles"/>.</summary>
    Task<bool> IsInAnyRoleAsync(IReadOnlyCollection<string> roles, CancellationToken ct);
}
