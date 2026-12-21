using System.Security.Claims;
using Genesis.Api.Infrastructure.Auth;
using Microsoft.AspNetCore.Http;

namespace Genesis.Api.Tests.Infrastructure;

/// <summary>
/// A caller snapshot reader for hosts without a database: every caller is an active user without roles whose e-mail is the
/// one in the token, so tests of the HTTP pipeline pass the active-caller gate. Test assembly only.
/// </summary>
internal sealed class TokenEchoSnapshotReader(IHttpContextAccessor accessor) : ICallerSnapshotReader
{
    public ValueTask<CallerSnapshot> ReadAsync(Guid userId, CancellationToken ct)
    {
        var email = accessor.HttpContext?.User.FindFirstValue("email")?.ToLowerInvariant();
        return ValueTask.FromResult(new CallerSnapshot(userId, CallerState.Active, email, [], [], null));
    }
}
