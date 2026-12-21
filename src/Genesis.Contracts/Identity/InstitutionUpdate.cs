using System.Text.Json.Serialization;

namespace Genesis.Contracts.Identity;

/// <summary>
/// Body of <c>PUT /institution</c>; the student domains must be a subset of the allowed domains, and at least one allowed
/// domain must be left for staff (one domain shared by staff and students is not supported).
/// </summary>
/// <param name="Name">Full name.</param>
/// <param name="ShortName">Short name or acronym.</param>
/// <param name="LogoUrl">Absolute https location of the logo (at most 2048 characters), or null.</param>
/// <param name="AllowedEmailDomains">E-mail domains that may sign in (at least one).</param>
/// <param name="StudentEmailDomains">The subset of allowed domains whose holders are students; not all of them.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record InstitutionUpdate(
    string Name,
    string ShortName,
    string? LogoUrl,
    IReadOnlyList<string> AllowedEmailDomains,
    IReadOnlyList<string> StudentEmailDomains);
