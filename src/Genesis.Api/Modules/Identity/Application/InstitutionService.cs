using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Identity.Domain;
using Genesis.Api.Modules.Identity.Persistence;
using Genesis.Contracts.Identity;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Identity.Application;

/// <summary>The institution record: the public read and the administrator's update (D-16).</summary>
internal sealed class InstitutionService(IUnitOfWork unitOfWork, ICallerContext caller)
{
    /// <summary>Longest logo address accepted.</summary>
    public const int MaxLogoUrlLength = 2048;

    /// <summary>An institution with the entity tag of its row.</summary>
    public sealed record View(InstitutionDto Institution, string ETag);

    public async Task<IdentityResult<View>> GetAsync(CancellationToken ct)
    {
        // Anonymous: nobody is the actor, so the read runs as the system and exposes only the public projection.
        var context = RlsContext.Empty with { Kind = "system_job", Channel = "system", ActorKind = "system", ContextRef = Guid.CreateVersion7() };
        await using var scope = await unitOfWork.BeginAsync(context, ct);
        await using var db = scope.CreateDbContext<IdentityDbContext>();

        var institution = await db.Institutions.AsNoTracking().FirstOrDefaultAsync(ct);
        return institution is null ? NotFound() : IdentityResult<View>.Success(ToView(institution));
    }

    public async Task<IdentityResult<View>> UpdateAsync(InstitutionUpdate request, HttpRequest http, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(http);

        var context = await caller.GetRlsContextAsync(ct);
        try
        {
            await using var scope = await unitOfWork.BeginAsync(context, ct);
            await using var db = scope.CreateDbContext<IdentityDbContext>();

            var institution = await db.Institutions.FirstOrDefaultAsync(ct);
            if (institution is null)
            {
                return NotFound();
            }

            var current = ToView(institution).ETag;
            if (IdentityErrors.CheckPrecondition(http, current) is { } refused)
            {
                return IdentityResult<View>.Failed(refused);
            }

            var errors = Validate(request, out var allowed, out var students);
            if (errors.Count > 0)
            {
                return IdentityResult<View>.Invalid(errors);
            }

            institution.Name = request.Name.Trim();
            institution.ShortName = request.ShortName.Trim();
            institution.LogoUrl = string.IsNullOrWhiteSpace(request.LogoUrl) ? null : request.LogoUrl.Trim();
            institution.AllowedEmailDomains = allowed;
            institution.StudentEmailDomains = students;
            await db.SaveChangesAsync(ct);
            await scope.CommitAsync(ct);

            // Domains matter only at provisioning, so no cached snapshot depends on them.
            return IdentityResult<View>.Success(ToView(institution));
        }
        catch (Exception exception) when (exception is not OperationCanceledException && IdentityErrors.Translate<View>(exception) is { } failure)
        {
            return failure;
        }
    }

    private static Dictionary<string, string[]> Validate(InstitutionUpdate request, out string[] allowed, out string[] students)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(request.Name))
        {
            errors["name"] = ["Enter the institution's name."];
        }

        if (string.IsNullOrWhiteSpace(request.ShortName))
        {
            errors["shortName"] = ["Enter the institution's short name."];
        }

        allowed = Domains(request.AllowedEmailDomains, "allowedEmailDomains", errors);
        students = Domains(request.StudentEmailDomains, "studentEmailDomains", errors);
        if (allowed.Length == 0 && !errors.ContainsKey("allowedEmailDomains"))
        {
            errors["allowedEmailDomains"] = ["At least one e-mail domain is needed."];
        }

        if (!errors.ContainsKey("studentEmailDomains") && students.Except(allowed, StringComparer.Ordinal).Any())
        {
            errors["studentEmailDomains"] = ["Every student domain must also be an allowed domain."];
        }
        else if (!errors.ContainsKey("studentEmailDomains") && allowed.Length > 0 && !allowed.Except(students, StringComparer.Ordinal).Any())
        {
            // Staff are invited on a domain that is not a student one; a domain shared by staff and students would make
            // every staff member a student and refuse every invitation.
            errors["studentEmailDomains"] = ["Keep at least one allowed domain for staff; one domain shared by staff and students is not supported."];
        }

        if (LogoError(request.LogoUrl) is { } logo)
        {
            errors["logoUrl"] = [logo];
        }

        return errors;
    }

    // The logo is the one free-form URL shown to anonymous visitors: an absolute https address of bounded length, nothing else.
    private static string? LogoError(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        if (trimmed.Length > MaxLogoUrlLength)
        {
            return $"Use at most {MaxLogoUrlLength} characters.";
        }

        return Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(uri.UserInfo)
            ? null
            : "Use an absolute https address.";
    }

    private static string[] Domains(IReadOnlyList<string>? values, string field, Dictionary<string, string[]> errors)
    {
        var domains = new List<string>();
        foreach (var raw in values ?? [])
        {
            var domain = raw?.Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(domain) || domain.Contains('@', StringComparison.Ordinal) || domain.Any(char.IsWhiteSpace) || !domain.Contains('.', StringComparison.Ordinal))
            {
                errors[field] = ["Use bare domains such as example.ro, without @ or spaces."];
                return [];
            }

            if (!domains.Contains(domain, StringComparer.Ordinal))
            {
                domains.Add(domain);
            }
        }

        return [.. domains];
    }

    private static View ToView(Institution institution) =>
        new(
            new InstitutionDto(
                institution.Name,
                institution.ShortName,
                institution.LogoUrl,
                [.. institution.AllowedEmailDomains],
                [.. institution.StudentEmailDomains],
                institution.TimeZone),
            ConcurrencyHeaders.ForRow(institution.Id, institution.Version));

    private static IdentityResult<View> NotFound() =>
        IdentityResult<View>.Failed(StatusCodes.Status404NotFound, ErrorCodes.NotFound, "The institution is not set up.");
}
