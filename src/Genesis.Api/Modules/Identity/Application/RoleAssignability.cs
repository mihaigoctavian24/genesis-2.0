using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Contracts.Identity;

namespace Genesis.Api.Modules.Identity.Application;

/// <summary>Why a grant cannot be assigned by the caller.</summary>
/// <param name="Status">HTTP status of the refusal.</param>
/// <param name="Code">Stable problem code.</param>
/// <param name="Detail">Human-readable explanation.</param>
internal sealed record AssignabilityRefusal(int Status, string Code, string Detail);

/// <summary>
/// Who may grant which role (P12 table P12.8): an administrator any role in any scope; the general secretariat
/// faculty secretariat, dean office, teacher and student but never <c>admin</c> or <c>general_secretariat</c>; a faculty
/// secretariat only <c>teacher</c> in a faculty it holds the role in; everyone else nothing. A caller holding several
/// roles may do whatever any one of them allows.
/// </summary>
internal static class RoleAssignability
{
    private static readonly string[] GeneralSecretariatMay =
        [AppRoles.FacultySecretariat, AppRoles.DeanOffice, AppRoles.Teacher, AppRoles.Student];

    /// <summary>Null when the caller may grant (or revoke) <paramref name="target"/>; otherwise the refusal.</summary>
    /// <param name="callerRoles">The caller's effective role codes.</param>
    /// <param name="callerSecretariatFaculties">The faculties in which the caller holds <c>faculty_secretariat</c>.</param>
    /// <param name="target">The grant to assign.</param>
    public static AssignabilityRefusal? Check(
        IReadOnlyCollection<string> callerRoles,
        IReadOnlyCollection<Guid> callerSecretariatFaculties,
        RoleGrantDto target)
    {
        ArgumentNullException.ThrowIfNull(callerRoles);
        ArgumentNullException.ThrowIfNull(callerSecretariatFaculties);
        ArgumentNullException.ThrowIfNull(target);

        if (callerRoles.Contains(AppRoles.Admin, StringComparer.Ordinal))
        {
            return null;
        }

        if (callerRoles.Contains(AppRoles.GeneralSecretariat, StringComparer.Ordinal)
            && GeneralSecretariatMay.Contains(target.Role, StringComparer.Ordinal))
        {
            return null;
        }

        if (callerRoles.Contains(AppRoles.FacultySecretariat, StringComparer.Ordinal)
            && string.Equals(target.Role, AppRoles.Teacher, StringComparison.Ordinal)
            && target.FacultyId is { } faculty
            && callerSecretariatFaculties.Contains(faculty))
        {
            return null;
        }

        return Refusal();
    }

    /// <summary>Whether the roles see every account and invitation of the institution: the administrator and the general secretariat.</summary>
    public static bool SeesAll(IReadOnlyCollection<string> roles)
    {
        ArgumentNullException.ThrowIfNull(roles);
        return roles.Contains(AppRoles.Admin, StringComparer.Ordinal) || roles.Contains(AppRoles.GeneralSecretariat, StringComparer.Ordinal);
    }

    /// <summary>Whether the account's role set includes a role only an administrator may change.</summary>
    public static bool IsElevated(IEnumerable<string> roles) =>
        roles.Any(role => AppRoles.ElevatedByMfa.Contains(role, StringComparer.Ordinal));

    /// <summary>The refusal of a change to the caller's own account or to an account of a higher authority.</summary>
    public static AssignabilityRefusal Refusal() =>
        new(StatusCodes.Status403Forbidden, ErrorCodes.IdentityUserRoleNotAssignable, "You may not assign this role in this scope.");
}
