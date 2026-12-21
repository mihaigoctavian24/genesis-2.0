using System.Globalization;
using System.Text.Json;

namespace Genesis.Api.Modules.Academic.Domain;

/// <summary>
/// The nominal weekly hours of a course by activity type (<c>{"lecture":2,"seminar":1}</c>): whole hours from 0 to
/// <see cref="MaxHours"/>, the keys the four activity types of an offering component.
/// </summary>
internal static class NominalHours
{
    /// <summary>Most hours one activity type takes in a week.</summary>
    public const int MaxHours = 40;

    /// <summary>The activity types a course has hours for.</summary>
    public static readonly IReadOnlyList<string> ActivityTypes = ["lecture", "seminar", "lab", "project"];

    /// <summary>
    /// The hours as the stored JSON and as a dictionary, or the reason they are not valid. An absent value is not valid; an
    /// empty object is (a course without taught hours). Keys are lower case; a fractional, negative or too large value is refused.
    /// </summary>
    public static (IReadOnlyDictionary<string, int>? Hours, string? Error) Validate(IReadOnlyDictionary<string, decimal>? input)
    {
        if (input is null)
        {
            return (null, "The weekly hours are required; give an object such as {\"lecture\":2,\"seminar\":1}.");
        }

        var hours = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var (key, value) in input)
        {
            if (!ActivityTypes.Contains(key, StringComparer.Ordinal))
            {
                return (null, string.Create(CultureInfo.InvariantCulture, $"'{Shorten(key)}' is not an activity type; use {string.Join(", ", ActivityTypes)}."));
            }

            if (value < 0)
            {
                return (null, string.Create(CultureInfo.InvariantCulture, $"The hours of {key} cannot be negative."));
            }

            if (value != decimal.Truncate(value))
            {
                return (null, string.Create(CultureInfo.InvariantCulture, $"The hours of {key} must be a whole number."));
            }

            if (value > MaxHours)
            {
                return (null, string.Create(CultureInfo.InvariantCulture, $"The hours of {key} are at most {MaxHours} a week."));
            }

            hours[key] = (int)value;
        }

        return (hours, null);
    }

    /// <summary>The stored JSON of validated hours, keys in a fixed order.</summary>
    public static string ToJson(IReadOnlyDictionary<string, int> hours)
    {
        ArgumentNullException.ThrowIfNull(hours);
        return JsonSerializer.Serialize(hours.OrderBy(h => h.Key, StringComparer.Ordinal).ToDictionary(h => h.Key, h => h.Value));
    }

    /// <summary>The hours of a stored JSON object; entries that are not whole numbers are skipped.</summary>
    public static IReadOnlyDictionary<string, int> FromJson(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        var hours = new SortedDictionary<string, int>(StringComparer.Ordinal);
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (property.Value.ValueKind == JsonValueKind.Number && property.Value.TryGetInt32(out var value))
                {
                    hours[property.Name] = value;
                }
            }
        }

        return hours;
    }

    private static string Shorten(string key) =>
        new(key.Where(c => !char.IsControl(c)).Take(30).ToArray());
}
