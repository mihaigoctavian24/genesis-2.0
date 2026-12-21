using Genesis.Api.Modules.Identity.Domain;

namespace Genesis.Api.Modules.Identity.Application;

/// <summary>E-mail address normalisation and the institution's domain rules; the domain match is exact, never a sub-domain.</summary>
internal static class EmailDomains
{
    /// <summary>The address trimmed and lower-cased, the form stored and compared everywhere.</summary>
    public static string Normalize(string email)
    {
        ArgumentNullException.ThrowIfNull(email);
        return email.Trim().ToLowerInvariant();
    }

    /// <summary>The part after the last <c>@</c>, or null when the address has no local part or no domain.</summary>
    public static string? DomainOf(string email)
    {
        ArgumentNullException.ThrowIfNull(email);
        var at = email.LastIndexOf('@');
        return at < 1 || at == email.Length - 1 ? null : email[(at + 1)..];
    }

    /// <summary>The part before the last <c>@</c>, or null when the address has no local part or no domain.</summary>
    public static string? LocalPartOf(string email)
    {
        ArgumentNullException.ThrowIfNull(email);
        var at = email.LastIndexOf('@');
        return at < 1 || at == email.Length - 1 ? null : email[..at];
    }

    /// <summary>Whether <paramref name="domain"/> is one of the institution's student domains.</summary>
    internal static bool IsStudent(string? domain, Institution institution)
    {
        ArgumentNullException.ThrowIfNull(institution);
        return domain is not null && institution.StudentEmailDomains.Contains(domain, StringComparer.Ordinal);
    }

    /// <summary>Whether <paramref name="domain"/> is one of the institution's allowed domains.</summary>
    internal static bool IsAllowed(string? domain, Institution institution)
    {
        ArgumentNullException.ThrowIfNull(institution);
        return domain is not null && institution.AllowedEmailDomains.Contains(domain, StringComparer.Ordinal);
    }
}
