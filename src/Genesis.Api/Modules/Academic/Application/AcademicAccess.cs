using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Modules.Academic.Public;

namespace Genesis.Api.Modules.Academic.Application;

/// <summary>
/// The resource check of the faculty-scoped Academic writes (D-14): the caller must be the secretariat of the faculty that owns
/// the program. The endpoints' services and the scope-taking ports both go through it, so an import cannot skip it.
/// </summary>
internal sealed class AcademicAccess(IFacultyScopeAuthorizer faculty)
{
    /// <summary>Null when the caller may change the data of <paramref name="facultyId"/>; otherwise the 403 refusal.</summary>
    public async Task<AcademicFailure?> RequireManageAsync(Guid facultyId, CancellationToken ct) =>
        await faculty.CanManageAsync(facultyId, ct) ? null : AcademicValidation.Forbidden();
}
