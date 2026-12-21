namespace Genesis.Api.Infrastructure.Auth;

/// <inheritdoc />
internal sealed class FacultyScopeAuthorizer(ICallerContext caller) : IFacultyScopeAuthorizer
{
    private static readonly string[] GlobalReaders = [AppRoles.Admin, AppRoles.GeneralSecretariat];

    public async ValueTask<bool> CanManageAsync(Guid facultyId, CancellationToken ct) =>
        (await caller.FacultyIdsForAsync(AppRoles.FacultySecretariat, ct)).Contains(facultyId);

    public async ValueTask<bool> CanReadAsync(Guid facultyId, CancellationToken ct)
    {
        if (await caller.IsInAnyRoleAsync(GlobalReaders, ct))
        {
            return true;
        }

        return (await caller.FacultyIdsForAsync(AppRoles.FacultySecretariat, ct)).Contains(facultyId)
            || (await caller.FacultyIdsForAsync(AppRoles.DeanOffice, ct)).Contains(facultyId);
    }

    public async ValueTask<bool> CanReadDetailAsync(Guid facultyId, bool isPublished, CancellationToken ct)
    {
        if (await CanReadAsync(facultyId, ct))
        {
            return true;
        }

        // A published version is the shared timetable; the secretariat of another faculty may look at it.
        return isPublished && (await caller.FacultyIdsForAsync(AppRoles.FacultySecretariat, ct)).Count > 0;
    }
}
