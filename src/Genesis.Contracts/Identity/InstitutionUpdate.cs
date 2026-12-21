using System.Text.Json.Serialization;

namespace Genesis.Contracts.Identity;

/// <summary>Body of <c>PUT /institution</c>; the student domains must be a subset of the allowed domains.</summary>
/// <param name="Name">Full name.</param>
/// <param name="ShortName">Short name or acronym.</param>
/// <param name="LogoUrl">Location of the logo, or null.</param>
/// <param name="AllowedEmailDomains">E-mail domains that may sign in (at least one).</param>
/// <param name="StudentEmailDomains">The subset of allowed domains whose holders are students.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record InstitutionUpdate(
    string Name,
    string ShortName,
    string? LogoUrl,
    IReadOnlyList<string> AllowedEmailDomains,
    IReadOnlyList<string> StudentEmailDomains);
