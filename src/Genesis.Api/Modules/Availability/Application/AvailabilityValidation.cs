using System.Globalization;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Availability.Public;

namespace Genesis.Api.Modules.Availability.Application;

/// <summary>The field checks of the Availability bodies, shared by the API and the import, and the refusals they answer with.</summary>
internal static class AvailabilityValidation
{
    public const int MaxNameLength = 200;
    public const int MaxEmailLength = 254;

    /// <summary>The trimmed value when it has 1 to <paramref name="max"/> characters and no control character; otherwise null and an error under <paramref name="field"/>.</summary>
    public static string? Required(string? value, string field, int max, Dictionary<string, string[]> errors)
    {
        var trimmed = value?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 || trimmed.Length > max || trimmed.Any(char.IsControl))
        {
            errors[field] = [string.Create(CultureInfo.InvariantCulture, $"A value has 1 to {max} characters and no control characters.")];
            return null;
        }

        return trimmed;
    }

    /// <summary>The trimmed value, or null for an empty one; an error under <paramref name="field"/> when it is longer than <paramref name="max"/> or has a control character.</summary>
    public static string? Optional(string? value, string field, int max, Dictionary<string, string[]> errors)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        if (trimmed.Length > max || trimmed.Any(char.IsControl))
        {
            errors[field] = [string.Create(CultureInfo.InvariantCulture, $"A value has at most {max} characters and no control characters.")];
            return null;
        }

        return trimmed;
    }

    /// <summary>Whether <paramref name="value"/> is one of <paramref name="allowed"/>; otherwise an error under <paramref name="field"/> naming the choices.</summary>
    public static bool OneOf(string? value, IReadOnlyList<string> allowed, string field, Dictionary<string, string[]> errors)
    {
        if (value is not null && allowed.Contains(value, StringComparer.Ordinal))
        {
            return true;
        }

        errors[field] = [$"Use one of: {string.Join(", ", allowed)}."];
        return false;
    }

    /// <summary>The address trimmed and lower-cased, the form stored and compared everywhere; null with an error under <c>email</c> when it is not well formed.</summary>
    public static string? Email(string? value, Dictionary<string, string[]> errors)
    {
        var email = value?.Trim().ToLowerInvariant() ?? string.Empty;
        var at = email.IndexOf('@', StringComparison.Ordinal);
        var wellFormed = at > 0
            && at < email.Length - 1
            && email.Length <= MaxEmailLength
            && email.IndexOf('@', at + 1) < 0
            && !email.Any(c => char.IsWhiteSpace(c) || char.IsControl(c));
        if (!wellFormed)
        {
            errors["email"] = ["Use an e-mail address such as name@example.org."];
            return null;
        }

        return email;
    }

    public static AvailabilityFailure Invalid(Dictionary<string, string[]> errors, string detail) =>
        new(StatusCodes.Status422UnprocessableEntity, ErrorCodes.ValidationFailed, detail, errors);

    public static AvailabilityResult<T> InvalidResult<T>(Dictionary<string, string[]> errors, string detail) =>
        AvailabilityResult.Failed<T>(Invalid(errors, detail));

    public static AvailabilityResult<T> NotFound<T>(string what) =>
        AvailabilityResult.Failed<T>(StatusCodes.Status404NotFound, ErrorCodes.NotFound, $"The {what} does not exist.");

    public static AvailabilityFailure Forbidden(string detail) =>
        new(StatusCodes.Status403Forbidden, ErrorCodes.Forbidden, detail);

    public static AvailabilityFailure NotAffiliated() =>
        new(
            StatusCodes.Status403Forbidden,
            ErrorCodes.AvailabilityTeacherNotAffiliated,
            "The availability of a teacher can be changed only by the teacher and by the secretariat of a faculty the teacher is affiliated with.");
}
