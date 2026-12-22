namespace Genesis.Contracts.Identity;

/// <summary>The authenticated caller as the database knows them (P09 §3.1, <c>GET /me</c>).</summary>
/// <param name="Id">The account id, the <c>sub</c> claim of the access token.</param>
/// <param name="Email">The account's e-mail address.</param>
/// <param name="DisplayName">The name shown in the interface.</param>
/// <param name="Language">Interface language, <c>ro</c> or <c>en</c>.</param>
/// <param name="Status">Account status: <c>active</c>, <c>suspended</c> or <c>deactivated</c>.</param>
/// <param name="Roles">Every role grant of the account, before second-factor filtering.</param>
/// <param name="TeacherId">The teacher record linked to the account, or null when there is none.</param>
/// <param name="StudentGroups">The student groups the account belongs to.</param>
/// <param name="State"><c>active</c>, or <c>student_without_group</c> for a student who belongs to no group yet.</param>
/// <param name="Mfa">Whether the account needs a second factor and the assurance level of this session.</param>
/// <param name="PrivacyNotice">The current version of the privacy notice and the one this account last confirmed.</param>
public sealed record MeDto(
    Guid Id,
    string Email,
    string DisplayName,
    string Language,
    string Status,
    IReadOnlyList<RoleGrantDto> Roles,
    Guid? TeacherId,
    IReadOnlyList<Guid> StudentGroups,
    string State,
    MfaDto Mfa,
    PrivacyNoticeDto PrivacyNotice);

/// <summary>A role granted to an account.</summary>
/// <param name="Role">Role code: <c>admin</c>, <c>general_secretariat</c>, <c>faculty_secretariat</c>, <c>dean_office</c>, <c>teacher</c> or <c>student</c>.</param>
/// <param name="FacultyId">The faculty the grant is scoped to, or null.</param>
/// <param name="ProgramId">The program the grant is scoped to, or null.</param>
public sealed record RoleGrantDto(string Role, Guid? FacultyId, Guid? ProgramId);

/// <summary>Second-factor state of the caller.</summary>
/// <param name="Required">True when the account holds <c>admin</c> or <c>general_secretariat</c>, which work only in an <c>aal2</c> session.</param>
/// <param name="Aal">Assurance level of the current session: <c>aal1</c> or <c>aal2</c>.</param>
public sealed record MfaDto(bool Required, string Aal);

/// <summary>Where the account stands with the privacy notice (GDPR art. 13).</summary>
/// <param name="CurrentVersion">The version of the notice in force.</param>
/// <param name="SeenVersion">The version the account last confirmed, or null when it never confirmed one.</param>
public sealed record PrivacyNoticeDto(string CurrentVersion, string? SeenVersion);

/// <summary>The confirmation of the privacy notice (<c>POST /me/privacy-notice</c>).</summary>
/// <param name="Version">The version being confirmed; only the current one is accepted.</param>
public sealed record PrivacyNoticeConfirmation(string Version);
