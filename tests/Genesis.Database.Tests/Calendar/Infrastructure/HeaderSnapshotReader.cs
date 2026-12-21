using Genesis.Api.Infrastructure.Auth;
using Microsoft.AspNetCore.Http;

namespace Genesis.Database.Tests.Calendar.Infrastructure;

/// <summary>
/// Builds the caller snapshot from the request headers: roles from <c>X-Test-Roles</c> (comma separated), the faculties of
/// the faculty-scoped roles from the optional <c>X-Test-Faculties</c>, always an active user. It replaces the database
/// reader inside the Calendar test host only. Test assembly only.
/// </summary>
internal sealed class HeaderSnapshotReader(IHttpContextAccessor accessor) : ICallerSnapshotReader
{
    public const string RolesHeader = "X-Test-Roles";

    public const string FacultiesHeader = "X-Test-Faculties";

    private static readonly string[] FacultyScoped = [AppRoles.FacultySecretariat, AppRoles.DeanOffice];

    public ValueTask<CallerSnapshot> ReadAsync(Guid userId, CancellationToken ct)
    {
        var headers = accessor.HttpContext?.Request.Headers;
        var roles = Split(headers?[RolesHeader].ToString());
        var faculties = Split(headers?[FacultiesHeader].ToString()).Select(Guid.Parse).ToArray();

        var scoped = new List<ScopedRole>();
        foreach (var role in roles)
        {
            if (FacultyScoped.Contains(role, StringComparer.Ordinal) && faculties.Length > 0)
            {
                scoped.AddRange(faculties.Select(faculty => new ScopedRole(role, faculty, null)));
            }
            else
            {
                scoped.Add(new ScopedRole(role, null, null));
            }
        }

        return ValueTask.FromResult(new CallerSnapshot(userId, CallerState.Active, $"{userId:N}@example.test", scoped, [], null));
    }

    private static string[] Split(string? header) =>
        (header ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
