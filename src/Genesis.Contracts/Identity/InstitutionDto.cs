namespace Genesis.Contracts.Identity;

/// <summary>
/// The public face of the institution (<c>GET /institution</c>, readable without signing in). Every field is public by
/// design, the student domains included: the sign-in screen tells students which address creates their account, and the
/// sign-up refusal already lists every allowed domain.
/// </summary>
/// <param name="Name">Full name.</param>
/// <param name="ShortName">Short name or acronym.</param>
/// <param name="LogoUrl">Absolute https location of the logo (at most 2048 characters), or null.</param>
/// <param name="AllowedEmailDomains">E-mail domains that may sign in.</param>
/// <param name="StudentEmailDomains">The subset of allowed domains whose holders are students; at least one allowed domain is not in it.</param>
/// <param name="TimeZone">IANA time zone of the institution, for example <c>Europe/Bucharest</c>; the interface shows every date and time in it.</param>
public sealed record InstitutionDto(
    string Name,
    string ShortName,
    string? LogoUrl,
    IReadOnlyList<string> AllowedEmailDomains,
    IReadOnlyList<string> StudentEmailDomains,
    string TimeZone);
