using System.Text.Json.Serialization;

namespace Genesis.Contracts.Identity;

/// <summary>An account as listed and shown to administrators.</summary>
/// <param name="Id">The account id.</param>
/// <param name="Email">The account's e-mail address.</param>
/// <param name="DisplayName">The name shown in the interface.</param>
/// <param name="Status"><c>active</c>, <c>suspended</c> or <c>deactivated</c>.</param>
/// <param name="Roles">Every role grant of the account.</param>
/// <param name="CreatedAt">When the account was created.</param>
public sealed record UserDto(
    Guid Id,
    string Email,
    string DisplayName,
    string Status,
    IReadOnlyList<RoleGrantDto> Roles,
    DateTimeOffset CreatedAt);

/// <summary>Body of <c>PUT /users/{id}/roles</c>: the complete new set of grants.</summary>
/// <param name="Roles">At least one grant; replaces the current set.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record UserRolesUpdate(IReadOnlyList<RoleGrantDto> Roles);

/// <summary>Body of the status changes of an account.</summary>
/// <param name="Reason">Why the account changes status; kept with the account, at most 500 characters.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record UserStatusChange(string? Reason = null);
