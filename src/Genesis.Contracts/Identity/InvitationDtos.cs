using System.Text.Json.Serialization;

namespace Genesis.Contracts.Identity;

/// <summary>Body of <c>POST /users/invitations</c>: one to 500 rows.</summary>
/// <param name="Rows">The invitations to create.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record InvitationRequest(IReadOnlyList<InvitationRow> Rows);

/// <summary>One person to invite and the role they receive on first sign-in.</summary>
/// <param name="Email">The institution e-mail address of the invited person.</param>
/// <param name="Role">Role code granted on acceptance.</param>
/// <param name="FacultyId">The faculty the role is scoped to; required for <c>faculty_secretariat</c> and <c>dean_office</c>.</param>
/// <param name="ProgramId">The program the role is scoped to, which must belong to <paramref name="FacultyId"/>.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record InvitationRow(string Email, string Role, Guid? FacultyId = null, Guid? ProgramId = null);

/// <summary>The answer to a bulk invitation: where invited people sign in, and what happened to each row.</summary>
/// <param name="SignInUrl">The address of the sign-in page to hand to the invited people; no e-mail is sent.</param>
/// <param name="Rows">One result per request row, in request order.</param>
public sealed record InvitationResultDto(string SignInUrl, IReadOnlyList<InvitationRowResult> Rows);

/// <summary>What happened to one invitation row.</summary>
/// <param name="Index">Zero-based position of the row in the request.</param>
/// <param name="Email">The normalised address of the row.</param>
/// <param name="Outcome">
/// <c>created</c>, <c>already_invited</c>, <c>already_user</c>, <c>refused</c> or <c>not_created</c>. A faculty secretariat
/// learns <c>already_user</c> only for an account with a grant in one of its faculties and <c>already_invited</c> only for
/// its own invitations; any other account or pending invitation of the address is the neutral <c>not_created</c>.
/// </param>
/// <param name="InvitationId">The invitation created for the row, or null.</param>
/// <param name="Code">The problem code of a refused row, or null.</param>
public sealed record InvitationRowResult(int Index, string Email, string Outcome, Guid? InvitationId, string? Code);

/// <summary>An invitation as listed.</summary>
/// <param name="Id">The invitation id.</param>
/// <param name="Email">The invited address.</param>
/// <param name="Grants">The roles granted when the invitation is accepted.</param>
/// <param name="Status"><c>pending</c>, <c>accepted</c>, <c>expired</c> or <c>revoked</c>.</param>
/// <param name="ExpiresAt">When a pending invitation stops working.</param>
/// <param name="InvitedBy">The user who invited, or null for the first administrator.</param>
/// <param name="CreatedAt">When the invitation was created.</param>
public sealed record InvitationDto(
    Guid Id,
    string Email,
    IReadOnlyList<RoleGrantDto> Grants,
    string Status,
    DateTimeOffset ExpiresAt,
    Guid? InvitedBy,
    DateTimeOffset CreatedAt);
