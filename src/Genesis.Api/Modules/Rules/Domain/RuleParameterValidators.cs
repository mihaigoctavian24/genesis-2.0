using System.Globalization;
using System.Text.Json;

namespace Genesis.Api.Modules.Rules.Domain;

/// <summary>One thing wrong with a rule's parameters or strength.</summary>
/// <param name="Path">The field in the request, such as <c>params.hours</c> or <c>strength</c>.</param>
/// <param name="Code">One of <see cref="RuleIssueCodes"/>.</param>
/// <param name="Message">A short explanation in English.</param>
internal sealed record RuleParamIssue(string Path, string Code, string Message);

/// <summary>The codes of <see cref="RuleParamIssue"/>.</summary>
internal static class RuleIssueCodes
{
    /// <summary>A parameter is missing or has a value the type does not accept.</summary>
    public const string ParamsInvalid = "rules.params.invalid";

    /// <summary>The <c>params</c> object has a member the type does not define.</summary>
    public const string UnknownMember = "rules.params.unknown_member";

    /// <summary>The strength is not the one the type fixes.</summary>
    public const string StrengthFixed = "rules.strength.fixed";
}

/// <summary>
/// The validators of rule parameters (SRS-RUL-03), written by hand against a <see cref="RuleTypeDefinition"/>: the same fields
/// the served JSON schema is generated from. They never recurse and never use reflection, so a hostile document costs a bounded
/// amount of work.
/// </summary>
internal static class RuleParameterValidators
{
    /// <summary>Everything wrong with <paramref name="parameters"/> for the type; empty when it is valid.</summary>
    public static IReadOnlyList<RuleParamIssue> Validate(RuleTypeDefinition type, JsonElement parameters)
    {
        ArgumentNullException.ThrowIfNull(type);

        if (parameters.ValueKind != JsonValueKind.Object)
        {
            return [new RuleParamIssue("params", RuleIssueCodes.ParamsInvalid, "The parameters are a JSON object.")];
        }

        var issues = new List<RuleParamIssue>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var member in parameters.EnumerateObject())
        {
            var path = "params." + member.Name;
            if (!seen.Add(member.Name))
            {
                issues.Add(new RuleParamIssue(path, RuleIssueCodes.ParamsInvalid, "The member is given twice."));
                continue;
            }

            var field = type.Fields.FirstOrDefault(f => f.Name == member.Name);
            if (field is null)
            {
                issues.Add(new RuleParamIssue(path, RuleIssueCodes.UnknownMember, $"The type {type.Key} has no parameter {member.Name}."));
                continue;
            }

            if (CheckValue(field, member.Value) is { } message)
            {
                issues.Add(new RuleParamIssue(path, RuleIssueCodes.ParamsInvalid, message));
            }
        }

        foreach (var field in type.Fields.Where(f => f.Required && !seen.Contains(f.Name)))
        {
            issues.Add(new RuleParamIssue("params." + field.Name, RuleIssueCodes.ParamsInvalid, "The parameter is required."));
        }

        if (issues.Count == 0)
        {
            CheckOrder(type, parameters, issues);
        }

        return issues;
    }

    /// <summary>The refusal of a strength the type does not allow, or null: <c>blocked_window</c> and <c>online_weeks</c> are always hard, <c>avoid_window</c> always soft.</summary>
    public static RuleParamIssue? CheckStrength(RuleTypeDefinition type, string strength)
    {
        ArgumentNullException.ThrowIfNull(type);

        return type.FixedStrength is { } fixedStrength && fixedStrength != strength
            ? new RuleParamIssue("strength", RuleIssueCodes.StrengthFixed, $"The type {type.Key} is always {fixedStrength}.")
            : null;
    }

    // A pair of times must run forward: from before to.
    private static void CheckOrder(RuleTypeDefinition type, JsonElement parameters, List<RuleParamIssue> issues)
    {
        if (type.Fields.Any(f => f.Name == "from") && RuleParameterReader.Minute(parameters, "from") is { } from && RuleParameterReader.Minute(parameters, "to") is { } to && from >= to)
        {
            issues.Add(new RuleParamIssue("params.to", RuleIssueCodes.ParamsInvalid, "The end must be after the start."));
        }
    }

    private static string? CheckValue(RuleField field, JsonElement value) => field.Kind switch
    {
        RuleFieldKind.Integer => CheckInteger(value, field.Min, field.Max, field.Step),
        RuleFieldKind.IsoDay => CheckInteger(value, 1, 7, 1),
        RuleFieldKind.IsoDayList => CheckList(value, 7, item => CheckInteger(item, 1, 7, 1)),
        RuleFieldKind.Time => CheckTime(value),
        RuleFieldKind.Uuid => CheckUuid(value),
        RuleFieldKind.UuidList => CheckList(value, RuleField.MaxIds, CheckUuid),
        RuleFieldKind.WeekMask => value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var bits) && bits > 0
            ? null
            : "Use a positive whole number: the weeks as a bit set.",
        _ => "The parameter has an unknown kind.",
    };

    private static string? CheckInteger(JsonElement value, long min, long max, long step)
    {
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt64(out var number))
        {
            return "Use a whole number.";
        }

        if (number < min || number > max)
        {
            return string.Create(CultureInfo.InvariantCulture, $"Use a number between {min} and {max}.");
        }

        return step > 1 && number % step != 0 ? string.Create(CultureInfo.InvariantCulture, $"Use a multiple of {step}.") : null;
    }

    private static string? CheckTime(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.String || !RuleParameterReader.TryParseTime(value.GetString(), out var minute))
        {
            return "Use a time as HH:mm.";
        }

        return minute % 5 != 0 ? "Use a time on a five-minute mark." : null;
    }

    private static string? CheckUuid(JsonElement value) =>
        value.ValueKind == JsonValueKind.String && Guid.TryParseExact(value.GetString(), "D", out var id) && id != Guid.Empty
            ? null
            : "Use an identifier.";

    private static string? CheckList(JsonElement value, int maxItems, Func<JsonElement, string?> checkItem)
    {
        if (value.ValueKind != JsonValueKind.Array)
        {
            return "Use a list.";
        }

        var count = value.GetArrayLength();
        if (count == 0 || count > maxItems)
        {
            return string.Create(CultureInfo.InvariantCulture, $"Use between 1 and {maxItems} values.");
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in value.EnumerateArray())
        {
            if (checkItem(item) is { } message)
            {
                return message;
            }

            if (!seen.Add(item.GetRawText().ToLowerInvariant()))
            {
                return "The values must be distinct.";
            }
        }

        return null;
    }
}
