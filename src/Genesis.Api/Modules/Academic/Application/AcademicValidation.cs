using System.Globalization;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Academic.Public;

namespace Genesis.Api.Modules.Academic.Application;

/// <summary>The field checks of the Academic bodies, shared by the API and the import, and the refusals they answer with.</summary>
internal static class AcademicValidation
{
    public const int MaxNameLength = 200;
    public const int MaxCodeLength = 50;
    public const int MaxLabelLength = 200;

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

    /// <summary>Whether <paramref name="value"/> lies in <paramref name="min"/> to <paramref name="max"/>; otherwise an error under <paramref name="field"/>.</summary>
    public static bool InRange(int value, int min, int max, string field, Dictionary<string, string[]> errors)
    {
        if (value >= min && value <= max)
        {
            return true;
        }

        errors[field] = [string.Create(CultureInfo.InvariantCulture, $"The value must be from {min} to {max}.")];
        return false;
    }

    public static AcademicFailure Invalid(Dictionary<string, string[]> errors, string detail) =>
        new(StatusCodes.Status422UnprocessableEntity, ErrorCodes.ValidationFailed, detail, errors);

    public static AcademicResult<T> InvalidResult<T>(Dictionary<string, string[]> errors, string detail) =>
        AcademicResult.Failed<T>(Invalid(errors, detail));

    public static AcademicResult<T> NotFound<T>(string what) =>
        AcademicResult.Failed<T>(StatusCodes.Status404NotFound, ErrorCodes.NotFound, $"The {what} does not exist.");

    public static AcademicFailure Forbidden() =>
        new(StatusCodes.Status403Forbidden, ErrorCodes.Forbidden, "The faculty's data can be changed only by its own secretariat.");
}
