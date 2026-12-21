namespace Genesis.Api.Infrastructure.Auth;

/// <summary>
/// The faculty-scope rules shared by every module that owns faculty data (D-22). A faculty's secretariat manages its own
/// data; reading the detail of a timetable version follows the published-versus-draft rule (SRS-IAM-07). All answers are
/// based on the caller's effective roles: nothing for an inactive account, and no administrator or general-secretariat
/// role in a session without a second factor.
/// </summary>
internal interface IFacultyScopeAuthorizer
{
    /// <summary>Whether the caller may change the data of <paramref name="facultyId"/>: the secretariat of that faculty.</summary>
    ValueTask<bool> CanManageAsync(Guid facultyId, CancellationToken ct);

    /// <summary>
    /// Whether the caller may read the data of <paramref name="facultyId"/>: administrator, general secretariat, and the
    /// faculty secretariat or dean office of that faculty.
    /// </summary>
    ValueTask<bool> CanReadAsync(Guid facultyId, CancellationToken ct);

    /// <summary>
    /// Whether the caller may read one timetable version of <paramref name="facultyId"/>. Everything is readable by those who
    /// <see cref="CanReadAsync"/>, and a published version also by the faculty secretariat of any other faculty; drafts of
    /// another faculty are not disclosed.
    /// </summary>
    ValueTask<bool> CanReadDetailAsync(Guid facultyId, bool isPublished, CancellationToken ct);
}
