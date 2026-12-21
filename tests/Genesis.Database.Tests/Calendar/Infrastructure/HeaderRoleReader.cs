using Genesis.Api.Infrastructure.Auth;
using Microsoft.AspNetCore.Http;

namespace Genesis.Database.Tests.Calendar.Infrastructure;

/// <summary>
/// Returns the roles named in the <c>X-Test-Roles</c> header (comma separated) of the current request. It replaces the
/// production fail-closed reader inside the test host only. Test assembly only.
/// </summary>
internal sealed class HeaderRoleReader(IHttpContextAccessor accessor) : IRoleReader
{
    public const string RolesHeader = "X-Test-Roles";

    public Task<IReadOnlyList<string>> GetRolesAsync(Guid userId, CancellationToken ct)
    {
        var header = accessor.HttpContext?.Request.Headers[RolesHeader].ToString() ?? string.Empty;
        IReadOnlyList<string> roles = header.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return Task.FromResult(roles);
    }
}
