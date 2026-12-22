using Genesis.Api.Infrastructure.Persistence;
using Genesis.Contracts.Identity;

namespace Genesis.Api.Modules.Identity.Public;

/// <summary>The result of <see cref="IInvitationIssuer.InviteAsync"/>.</summary>
/// <param name="DefaultLanguage">The institution's default language, which gives the sign-in address handed to the invited people.</param>
/// <param name="Rows">The outcome of every requested row, in request order.</param>
public sealed record InvitationOutcome(string DefaultLanguage, IReadOnlyList<InvitationRowResult> Rows);

/// <summary>What the registry already holds for an e-mail address: an account, a pending invitation, or neither.</summary>
/// <param name="UserId">The account with this address, or null.</param>
/// <param name="Roles">The role grants of that account.</param>
/// <param name="InvitationId">The invitation that is still pending for this address, or null.</param>
/// <param name="InvitedAs">The grants of that pending invitation.</param>
public sealed record AddressAccess(Guid? UserId, IReadOnlyList<RoleGrantDto> Roles, Guid? InvitationId, IReadOnlyList<RoleGrantDto> InvitedAs);

/// <summary>
/// Creates staff invitations inside the caller's unit of work: the same rules as <c>POST /users/invitations</c> (the institution's
/// e-mail domains, the shape of the grant, the role-assignability table of P12.8 and the visibility of other people's accounts).
/// It opens no unit of work of its own and sends no e-mail, so the invitations commit or roll back with whatever the caller does
/// (the invitation endpoint now, the users import as well).
/// </summary>
public interface IInvitationIssuer
{
    /// <summary>
    /// Adds the invitations of every acceptable row of <paramref name="request"/> on <paramref name="scope"/> and answers per row; a
    /// refused row does not fail the others. Nothing is committed here. Null when the institution is not set up.
    /// </summary>
    Task<InvitationOutcome?> InviteAsync(IUnitOfWorkScope scope, InvitationRequest request, CancellationToken ct);

    /// <summary>
    /// The account and the pending invitation of <paramref name="email"/>, for a caller that sees every account (the general
    /// secretariat and the administrator); null for any other caller, who is not told what exists elsewhere.
    /// </summary>
    Task<AddressAccess?> FindByEmailAsync(IUnitOfWorkScope scope, string email, CancellationToken ct);
}
