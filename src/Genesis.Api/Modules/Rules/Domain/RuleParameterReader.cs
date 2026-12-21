using System.Globalization;
using System.Text.Json;

namespace Genesis.Api.Modules.Rules.Domain;

/// <summary>Reads members of a <c>params</c> object that passed <see cref="RuleParameterValidators.Validate"/>.</summary>
internal static class RuleParameterReader
{
    /// <summary>The whole number of a member, or null when it is absent.</summary>
    public static int? Int(JsonElement parameters, string name) =>
        parameters.ValueKind == JsonValueKind.Object && parameters.TryGetProperty(name, out var value) && value.TryGetInt32(out var number)
            ? number
            : null;

    /// <summary>The bit set of a member, or null when it is absent.</summary>
    public static long? Long(JsonElement parameters, string name) =>
        parameters.ValueKind == JsonValueKind.Object && parameters.TryGetProperty(name, out var value) && value.TryGetInt64(out var number)
            ? number
            : null;

    /// <summary>The minutes since midnight of a <c>HH:mm</c> member, or null when it is absent or not a time.</summary>
    public static int? Minute(JsonElement parameters, string name) =>
        parameters.ValueKind == JsonValueKind.Object
        && parameters.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String
        && TryParseTime(value.GetString(), out var minute)
            ? minute
            : null;

    /// <summary>The ISO days of a list member, sorted and distinct; empty when it is absent.</summary>
    public static IReadOnlyList<int> Days(JsonElement parameters, string name)
    {
        if (parameters.ValueKind != JsonValueKind.Object || !parameters.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var days = new SortedSet<int>();
        foreach (var item in value.EnumerateArray())
        {
            if (item.TryGetInt32(out var day))
            {
                days.Add(day);
            }
        }

        return [.. days];
    }

    /// <summary>Parses a strict <c>HH:mm</c> (two digits each, 00:00 to 23:59) into minutes since midnight.</summary>
    public static bool TryParseTime(string? text, out int minute)
    {
        minute = 0;
        if (text is not { Length: 5 } || text[2] != ':')
        {
            return false;
        }

        if (!int.TryParse(text.AsSpan(0, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var hour)
            || !int.TryParse(text.AsSpan(3, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var minutes)
            || hour > 23
            || minutes > 59)
        {
            return false;
        }

        minute = (hour * 60) + minutes;
        return true;
    }
}
