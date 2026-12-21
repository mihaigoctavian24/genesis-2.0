using System.Globalization;
using System.Text.Json;

namespace Genesis.Api.Modules.Spaces.Domain;

/// <summary>The value types a room feature can have.</summary>
internal static class FeatureTypes
{
    public const string Boolean = "boolean";

    public const string Integer = "integer";

    public const string Enum = "enum";

    public const string Text = "text";

    public static readonly IReadOnlyList<string> All = [Boolean, Integer, Enum, Text];
}

/// <summary>A catalog entry as the validator sees it.</summary>
/// <param name="Key">The catalog key.</param>
/// <param name="ValueType">One of <see cref="FeatureTypes"/>.</param>
/// <param name="Options">The allowed values of an enum feature; empty otherwise.</param>
/// <param name="IsFilterable">Whether a room search may filter on the feature.</param>
internal sealed record FeatureDefinition(string Key, string ValueType, IReadOnlyList<string> Options, bool IsFilterable = true);

/// <summary>One thing wrong with a room's features.</summary>
/// <param name="Key">The feature key the problem is about; empty when it concerns the object as a whole.</param>
/// <param name="Message">What is wrong.</param>
/// <param name="Unknown">True when the key is not in the catalog.</param>
/// <param name="Suggestions">Catalog keys that look like the unknown key, closest first.</param>
internal sealed record FeatureIssue(string Key, string Message, bool Unknown = false, IReadOnlyList<string>? Suggestions = null);

/// <summary>The outcome of validating a features object.</summary>
/// <param name="Json">The features as canonical JSON, ready to store; meaningful only when there are no issues.</param>
/// <param name="Issues">Every problem found; empty when the features are valid.</param>
internal sealed record FeatureValidation(string Json, IReadOnlyList<FeatureIssue> Issues)
{
    public bool IsValid => Issues.Count == 0;
}

/// <summary>
/// Validates a room's <c>features</c> object against the room-feature catalog (SRS-SPA-04): every key exists, every value has
/// the declared type, and nothing is nested. The same code serves the API and the import, so the two cannot disagree.
/// </summary>
internal static class RoomFeatureValidator
{
    private const int MaxSuggestions = 3;
    private const int MaxDistance = 2;
    private const int PrefixLength = 3;
    private const int MaxTextLength = 200;
    private const int MaxFeatures = 100;

    /// <summary>
    /// Validates <paramref name="features"/>. A virtual room has no physical equipment, so it takes no integer feature (a count
    /// of computers, say); a physical room takes every type.
    /// </summary>
    public static FeatureValidation Validate(JsonElement features, IReadOnlyCollection<FeatureDefinition> catalog, bool isVirtual)
    {
        ArgumentNullException.ThrowIfNull(catalog);

        if (features.ValueKind != JsonValueKind.Object)
        {
            return new FeatureValidation("{}", [new FeatureIssue(string.Empty, "The features must be a JSON object.")]);
        }

        var byKey = catalog.ToDictionary(d => d.Key, StringComparer.Ordinal);
        var issues = new List<FeatureIssue>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var values = new List<(string Key, JsonElement Value)>();
        foreach (var property in features.EnumerateObject())
        {
            if (!seen.Add(property.Name))
            {
                issues.Add(new FeatureIssue(property.Name, "The key appears more than once."));
                continue;
            }

            if (!byKey.TryGetValue(property.Name, out var definition))
            {
                issues.Add(new FeatureIssue(property.Name, "The feature is not in the catalog.", Unknown: true, Suggestions: Suggest(property.Name, byKey.Keys)));
                continue;
            }

            if (Check(definition, property.Value, isVirtual) is { } message)
            {
                issues.Add(new FeatureIssue(property.Name, message));
                continue;
            }

            values.Add((property.Name, property.Value));
        }

        if (seen.Count > MaxFeatures)
        {
            issues.Add(new FeatureIssue(string.Empty, string.Create(CultureInfo.InvariantCulture, $"A room has at most {MaxFeatures} features.")));
        }

        return new FeatureValidation(issues.Count == 0 ? Canonical(values) : "{}", issues);
    }

    /// <summary>Catalog keys within edit distance 2 of <paramref name="key"/> or sharing its first three characters, closest first, at most three.</summary>
    public static IReadOnlyList<string> Suggest(string key, IEnumerable<string> catalogKeys)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(catalogKeys);

        var lower = key.ToLowerInvariant();
        return
        [
            .. catalogKeys
                .Select(candidate => (Key: candidate, Distance: Distance(lower, candidate.ToLowerInvariant()), SharesPrefix: SharesPrefix(lower, candidate.ToLowerInvariant())))
                .Where(c => c.Distance <= MaxDistance || c.SharesPrefix)
                .OrderBy(c => c.Distance)
                .ThenBy(c => c.Key, StringComparer.Ordinal)
                .Take(MaxSuggestions)
                .Select(c => c.Key),
        ];
    }

    private static string? Check(FeatureDefinition definition, JsonElement value, bool isVirtual)
    {
        if (isVirtual && definition.ValueType == FeatureTypes.Integer)
        {
            return "A virtual room has no physical equipment, so it takes no counted feature.";
        }

        return definition.ValueType switch
        {
            FeatureTypes.Boolean => value.ValueKind is JsonValueKind.True or JsonValueKind.False ? null : "The value must be true or false.",
            FeatureTypes.Integer => value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) && number >= 0
                ? null
                : "The value must be a whole number, zero or more.",
            FeatureTypes.Enum => value.ValueKind == JsonValueKind.String && definition.Options.Contains(value.GetString(), StringComparer.Ordinal)
                ? null
                : "The value must be one of: " + string.Join(", ", definition.Options) + ".",
            FeatureTypes.Text => value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 and <= MaxTextLength }
                ? null
                : string.Create(CultureInfo.InvariantCulture, $"The value must be text of 1 to {MaxTextLength} characters."),
            _ => "The feature has an unsupported type.",
        };
    }

    private static string Canonical(List<(string Key, JsonElement Value)> values)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            foreach (var (key, value) in values)
            {
                writer.WritePropertyName(key);
                value.WriteTo(writer);
            }

            writer.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    private static bool SharesPrefix(string left, string right) =>
        left.Length >= PrefixLength && right.Length >= PrefixLength
        && string.CompareOrdinal(left, 0, right, 0, PrefixLength) == 0;

    private static int Distance(string left, string right)
    {
        var previous = new int[right.Length + 1];
        var current = new int[right.Length + 1];
        for (var j = 0; j <= right.Length; j++)
        {
            previous[j] = j;
        }

        for (var i = 1; i <= left.Length; i++)
        {
            current[0] = i;
            for (var j = 1; j <= right.Length; j++)
            {
                var cost = left[i - 1] == right[j - 1] ? 0 : 1;
                current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + cost);
            }

            (previous, current) = (current, previous);
        }

        return previous[right.Length];
    }
}
