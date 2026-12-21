namespace Genesis.Contracts.Identity;

/// <summary>The public face of the institution (<c>GET /institution</c>, readable without signing in).</summary>
/// <param name="Name">Full name.</param>
/// <param name="ShortName">Short name or acronym.</param>
/// <param name="LogoUrl">Location of the logo, or null.</param>
/// <param name="AllowedEmailDomains">E-mail domains that may sign in.</param>
/// <param name="StudentEmailDomains">The subset of allowed domains whose holders are students.</param>
public sealed record InstitutionDto(
    string Name,
    string ShortName,
    string? LogoUrl,
    IReadOnlyList<string> AllowedEmailDomains,
    IReadOnlyList<string> StudentEmailDomains);
