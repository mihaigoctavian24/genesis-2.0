using Genesis.Api.Infrastructure.Persistence;

namespace Genesis.Api.Infrastructure.Auth;

/// <summary>The user that was just provisioned from a first sign-in.</summary>
/// <param name="UserId">The identity provider's subject, which is also the application user id.</param>
/// <param name="Email">The normalised (lower-case) e-mail address.</param>
/// <param name="IsStudent">Whether the address belongs to a student domain.</param>
public sealed record ProvisionedUser(Guid UserId, string Email, bool IsStudent);

/// <summary>
/// A side effect of provisioning a user that another module owns, such as linking a teacher record to the new account.
/// Calls go down the module levels and effects go up: Identity sits below the modules that implement this port, so it
/// raises the port instead of calling them. Implementations write through the <see cref="IUnitOfWorkScope"/> they are
/// given, so their changes commit or roll back with the provisioning, and never open a unit of work of their own.
/// </summary>
public interface IUserProvisioningParticipant
{
    /// <summary>Applies this module's part of provisioning <paramref name="user"/> inside the caller's transaction.</summary>
    Task OnUserProvisionedAsync(IUnitOfWorkScope scope, ProvisionedUser user, CancellationToken ct);
}
