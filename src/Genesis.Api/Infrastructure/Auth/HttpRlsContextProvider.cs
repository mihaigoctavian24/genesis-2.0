using System.Security.Claims;
using Genesis.Api.Infrastructure.Persistence;

namespace Genesis.Api.Infrastructure.Auth;

/// <summary>Builds the request's <see cref="RlsContext"/> from the authenticated caller; one instance per request.</summary>
internal sealed class HttpRlsContextProvider(IHttpContextAccessor accessor, IRoleReader roleReader)
    : ICallerContext, IRlsContextProvider
{
    private RlsContext? _context;

    public Guid UserId
    {
        get
        {
            var subject = accessor.HttpContext?.User.FindFirstValue("sub");
            return Guid.TryParse(subject, out var id)
                ? id
                : throw new InvalidOperationException("The request has no authenticated subject.");
        }
    }

    public RlsContext Current => _context
        ?? throw new InvalidOperationException("The request context has not been resolved; call GetRlsContextAsync first.");

    public async Task<RlsContext> GetRlsContextAsync(CancellationToken ct)
    {
        if (_context is not null)
        {
            return _context;
        }

        var userId = UserId;
        var roles = await roleReader.GetRolesAsync(userId, ct);
        _context = new RlsContext(
            userId,
            FacultyIds: [],
            Roles: roles,
            Kind: "api",
            Channel: "api",
            ActorKind: "user",
            ContextRef: Guid.CreateVersion7());
        return _context;
    }

    public async Task<bool> IsInAnyRoleAsync(IReadOnlyCollection<string> roles, CancellationToken ct)
    {
        var context = await GetRlsContextAsync(ct);
        return context.Roles.Any(role => roles.Contains(role, StringComparer.Ordinal));
    }
}
