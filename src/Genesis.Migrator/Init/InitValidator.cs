using System.Text.RegularExpressions;

namespace Genesis.Migrator.Init;

/// <summary>Checks an <see cref="InitConfig"/> before anything is written; every problem is reported, not only the first.</summary>
internal static partial class InitValidator
{
    [GeneratedRegex(@"^[a-z0-9]([a-z0-9.-]*[a-z0-9])?$")]
    private static partial Regex DomainPattern();

    // Same shape as faculty_short_code_ck and department_code_ck; codes are normalised to upper case before validation.
    [GeneratedRegex(@"^[A-Z][A-Z0-9_]{0,15}$")]
    private static partial Regex FacultyCodePattern();

    [GeneratedRegex(@"^#[0-9A-Fa-f]{6}$")]
    private static partial Regex ColorPattern();

    public static IReadOnlyList<string> Validate(InitConfig config)
    {
        var errors = new List<string>();
        var institution = config.Institution;

        Require(errors, institution.Name, "institution.name");
        Require(errors, institution.ShortName, "institution.shortName");
        if (institution.LogoUrl is not null
            && !(Uri.TryCreate(institution.LogoUrl, UriKind.Absolute, out var logo) && logo.Scheme == Uri.UriSchemeHttps))
        {
            errors.Add("institution.logoUrl must be an absolute https URL.");
        }

        if (institution.DefaultLanguage is not ("ro" or "en"))
        {
            errors.Add("institution.defaultLanguage must be 'ro' or 'en'.");
        }

        // PostgreSQL (AT TIME ZONE, occurrence materialisation) knows IANA names only; .NET with ICU also resolves
        // Windows ids such as "GTB Standard Time", so a resolved id must also be an IANA one.
        try
        {
            if (!TimeZoneInfo.FindSystemTimeZoneById(institution.TimeZone).HasIanaId)
            {
                errors.Add("institution.timeZone must be an IANA time zone id (for example Europe/Bucharest).");
            }
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException or ArgumentException)
        {
            errors.Add("institution.timeZone is not a known time zone.");
        }

        CheckDomains(errors, institution.AllowedEmailDomains, "institution.allowedEmailDomains");
        CheckDomains(errors, institution.StudentEmailDomains, "institution.studentEmailDomains");
        if (institution.AllowedEmailDomains.Count == 0)
        {
            errors.Add("institution.allowedEmailDomains must not be empty.");
        }

        if (!institution.StudentEmailDomains.All(institution.AllowedEmailDomains.Contains))
        {
            errors.Add("institution.studentEmailDomains must be a subset of institution.allowedEmailDomains.");
        }
        else if (institution.AllowedEmailDomains.Count > 0 && institution.AllowedEmailDomains.All(institution.StudentEmailDomains.Contains))
        {
            // Staff are invited on a domain that is not a student one: a single domain shared by staff and students is not
            // supported (every address on it would be provisioned as a student).
            errors.Add("institution.allowedEmailDomains must keep at least one staff domain that is not in studentEmailDomains; one domain shared by staff and students is not supported.");
        }

        if (config.Faculties.Count == 0)
        {
            errors.Add("faculties must not be empty.");
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < config.Faculties.Count; i++)
        {
            // JSON null elements are not covered by the nullable annotations of the element type.
            if (config.Faculties[i] is not { } faculty)
            {
                errors.Add($"faculties[{i}] must be an object, not null.");
                continue;
            }

            if (!FacultyCodePattern().IsMatch(faculty.ShortCode ?? string.Empty))
            {
                errors.Add($"faculties[{i}].shortCode must be 1-16 letters, digits or '_', starting with a letter (stored in upper case).");
            }
            else if (!seen.Add(faculty.ShortCode!))
            {
                errors.Add($"faculties[{i}].shortCode is duplicated.");
            }

            Require(errors, faculty.Name, $"faculties[{i}].name");
            if (!ColorPattern().IsMatch(faculty.Color ?? string.Empty))
            {
                errors.Add($"faculties[{i}].color must look like #RRGGBB.");
            }
        }

        CheckAccount(errors, config.FirstAdmin, "firstAdmin", institution);
        CheckAccount(errors, config.FirstGeneralSecretariat, "firstGeneralSecretariat", institution);
        if (string.Equals(config.FirstAdmin.Email, config.FirstGeneralSecretariat.Email, StringComparison.Ordinal))
        {
            errors.Add("firstAdmin.email and firstGeneralSecretariat.email must differ.");
        }

        if (config.InvitationValidDays is < 1 or > 365)
        {
            errors.Add("invitationValidDays must be between 1 and 365.");
        }

        return errors;
    }

    private static void Require(List<string> errors, string? value, string field)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            errors.Add($"{field} is required.");
        }
    }

    private static void CheckDomains(List<string> errors, IReadOnlyList<string> domains, string field)
    {
        foreach (var domain in domains)
        {
            if (!DomainPattern().IsMatch(domain ?? string.Empty))
            {
                errors.Add($"{field} has an invalid entry: domains are lowercase, without '@' or spaces.");
                return;
            }
        }
    }

    private static void CheckAccount(List<string> errors, AccountConfig account, string field, InstitutionConfig institution)
    {
        Require(errors, account.DisplayName, $"{field}.displayName");

        var email = account.Email ?? string.Empty;
        var at = email.IndexOf('@', StringComparison.Ordinal);
        if (at < 1 || at != email.LastIndexOf('@') || email.Any(char.IsUpper) || email.Any(char.IsWhiteSpace))
        {
            errors.Add($"{field}.email must be a lowercase address.");
            return;
        }

        var domain = email[(at + 1)..];
        if (!DomainPattern().IsMatch(domain))
        {
            errors.Add($"{field}.email has an invalid domain.");
        }
        else if (!institution.AllowedEmailDomains.Contains(domain))
        {
            errors.Add($"{field}.email is not on an allowed institution domain.");
        }
        else if (institution.StudentEmailDomains.Contains(domain))
        {
            errors.Add($"{field}.email is on a student domain; administrative accounts need a staff domain.");
        }
    }
}
