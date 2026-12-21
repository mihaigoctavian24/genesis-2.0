using System.Globalization;
using System.Text.Json;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Spaces.Public;

namespace Genesis.Api.Modules.Spaces.Application;

/// <summary>The field checks of building, room and catalog bodies, shared by the API and the import.</summary>
internal static class SpacesValidation
{
    public const int MaxNameLength = 200;
    public const int MaxAddressLength = 300;
    public const int MaxNumberLength = 20;
    public const int MaxLabelLength = 100;
    public const int MaxOptionLength = 50;
    public const int MaxOptions = 20;
    public const int MinFloor = -5;
    public const int MaxFloor = 100;
    public const int MaxCapacity = 100_000;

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

    /// <summary>The location as stored JSON; it must be an object, and <c>lat</c> and <c>lng</c>, when present, numbers in range.</summary>
    public static string? Geo(JsonElement? geo, Dictionary<string, string[]> errors)
    {
        if (geo is not { } value || value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (value.ValueKind != JsonValueKind.Object)
        {
            errors["geo"] = ["The location must be a JSON object."];
            return null;
        }

        foreach (var (name, limit) in new[] { ("lat", 90d), ("lng", 180d) })
        {
            if (value.TryGetProperty(name, out var coordinate)
                && !(coordinate.ValueKind == JsonValueKind.Number && coordinate.TryGetDouble(out var degrees) && Math.Abs(degrees) <= limit))
            {
                errors["geo"] = [string.Create(CultureInfo.InvariantCulture, $"{name} must be a number between -{limit} and {limit}.")];
                return null;
            }
        }

        return value.GetRawText();
    }

    public static SpacesFailure Invalid(Dictionary<string, string[]> errors, string detail) =>
        new(StatusCodes.Status422UnprocessableEntity, ErrorCodes.ValidationFailed, detail, errors);

    public static SpacesResult<T> InvalidResult<T>(Dictionary<string, string[]> errors, string detail) =>
        SpacesResult.Failed<T>(Invalid(errors, detail));

    public static SpacesResult<T> NotFound<T>(string what) =>
        SpacesResult.Failed<T>(StatusCodes.Status404NotFound, ErrorCodes.NotFound, $"The {what} does not exist.");
}
