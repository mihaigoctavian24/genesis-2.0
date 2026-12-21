using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Modules.Identity.Persistence;
using Genesis.Contracts.Identity;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Identity.Application;

/// <summary>
/// Checks that a role grant is well formed before the database sees it: a known role, the faculty scope its role needs
/// (<c>role_assignment_faculty_ck</c>), and a faculty and program that exist and belong together. Lookups are remembered
/// for the lifetime of the instance, so a bulk request reads each faculty and program once.
/// </summary>
internal sealed class GrantValidation(IdentityDbContext db)
{
    private readonly Dictionary<Guid, bool> _faculties = [];
    private readonly Dictionary<Guid, Guid?> _programs = [];

    /// <summary>The shape rules that need no lookup; null when the grant is acceptable.</summary>
    public static string? Shape(RoleGrantDto grant)
    {
        ArgumentNullException.ThrowIfNull(grant);
        if (grant.Role is null || !AppRoles.All.Contains(grant.Role, StringComparer.Ordinal))
        {
            return "Use one of the six role codes.";
        }

        if (AppRoles.ElevatedByMfa.Contains(grant.Role, StringComparer.Ordinal))
        {
            return grant.FacultyId is null && grant.ProgramId is null ? null : "This role applies to the whole institution; leave faculty and program empty.";
        }

        if (grant.Role is AppRoles.FacultySecretariat or AppRoles.DeanOffice && grant.FacultyId is null)
        {
            return "This role needs a faculty.";
        }

        return grant.ProgramId is not null && grant.FacultyId is null ? "A program needs its faculty." : null;
    }

    /// <summary>Shape and existence of the faculty and program; null when the grant is acceptable.</summary>
    public async Task<string?> ValidateAsync(RoleGrantDto grant, CancellationToken ct)
    {
        if (Shape(grant) is { } shape)
        {
            return shape;
        }

        if (grant.FacultyId is { } faculty && !await FacultyExistsAsync(faculty, ct))
        {
            return "The faculty does not exist.";
        }

        if (grant.ProgramId is { } program)
        {
            var owner = await ProgramFacultyAsync(program, ct);
            if (owner is null)
            {
                return "The program does not exist.";
            }

            if (owner != grant.FacultyId)
            {
                return "The program does not belong to the faculty.";
            }
        }

        return null;
    }

    private async Task<bool> FacultyExistsAsync(Guid id, CancellationToken ct)
    {
        if (!_faculties.TryGetValue(id, out var exists))
        {
            exists = await db.Faculties.AsNoTracking().AnyAsync(f => f.Id == id, ct);
            _faculties[id] = exists;
        }

        return exists;
    }

    private async Task<Guid?> ProgramFacultyAsync(Guid id, CancellationToken ct)
    {
        if (!_programs.TryGetValue(id, out var owner))
        {
            owner = await db.Programs.AsNoTracking().Where(p => p.Id == id).Select(p => (Guid?)p.FacultyId).FirstOrDefaultAsync(ct);
            _programs[id] = owner;
        }

        return owner;
    }
}
