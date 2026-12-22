using System.Collections.Immutable;
using System.Text.Json;
using Genesis.Scheduling.Rules;

namespace Genesis.Api.Modules.Rules.Domain;

/// <summary>The target kinds of a rule (SRS-RUL-01).</summary>
internal static class RuleTargetKinds
{
    public const string Teacher = "teacher";
    public const string Component = "component";
    public const string Section = "section";
    public const string Group = "group";
    public const string Program = "program";
    public const string Faculty = "faculty";

    public static readonly IReadOnlyList<string> All = [Teacher, Component, Section, Group, Program, Faculty];
}

/// <summary>The two strengths of a rule (BR-23).</summary>
internal static class RuleStrengths
{
    public const string Hard = "hard";
    public const string Soft = "soft";

    public static readonly IReadOnlyList<string> All = [Hard, Soft];
}

/// <summary>The kinds of value a parameter of a rule can hold.</summary>
internal enum RuleFieldKind
{
    /// <summary>A whole number within <see cref="RuleField.Min"/> and <see cref="RuleField.Max"/>.</summary>
    Integer,

    /// <summary>An ISO weekday, 1 (Monday) to 7 (Sunday).</summary>
    IsoDay,

    /// <summary>A non-empty list of distinct ISO weekdays.</summary>
    IsoDayList,

    /// <summary>A time of day as <c>HH:mm</c> on a five-minute mark.</summary>
    Time,

    /// <summary>The identifier of another row.</summary>
    Uuid,

    /// <summary>A non-empty list of distinct identifiers.</summary>
    UuidList,

    /// <summary>A set of semester weeks as a positive bit set (bit w-1 is week w).</summary>
    WeekMask,
}

/// <summary>One parameter of a rule type.</summary>
/// <param name="Name">The member name in the <c>params</c> object, <c>snake_case</c> like the examples of the data model.</param>
/// <param name="Kind">The kind of value.</param>
/// <param name="Required">Whether the member must be present.</param>
/// <param name="Min">Smallest value of an <see cref="RuleFieldKind.Integer"/>.</param>
/// <param name="Max">Largest value of an <see cref="RuleFieldKind.Integer"/>.</param>
/// <param name="Step">An <see cref="RuleFieldKind.Integer"/> must be a multiple of this; 1 for any.</param>
internal sealed record RuleField(string Name, RuleFieldKind Kind, bool Required = true, long Min = 0, long Max = 0, long Step = 1)
{
    /// <summary>Most identifiers a <see cref="RuleFieldKind.UuidList"/> holds.</summary>
    public const int MaxIds = 50;
}

/// <summary>
/// One rule type of the catalog (D-30): its target kinds, the strength it fixes, its parameters, the readable names, and how
/// its validated parameters map onto the typed form <see cref="RuleCombiner"/> reads. The validator, the JSON schema served by
/// <c>GET /rule-types</c> and the impact estimate are all derived from this one definition.
/// </summary>
/// <param name="Key">The <c>rule_type</c> value, <c>snake_case</c>.</param>
/// <param name="LabelRo">Romanian name.</param>
/// <param name="LabelEn">English name.</param>
/// <param name="Targets">The target kinds the type may be given to.</param>
/// <param name="FixedStrength"><c>hard</c> or <c>soft</c> when the type has only that strength (BR-23); null when the secretariat chooses.</param>
/// <param name="Fields">The parameters.</param>
/// <param name="IsTemporal">Whether the type restricts when activities may start, so an impact on the grid can be estimated (D-34).</param>
/// <param name="Map">Maps validated parameters to the typed form of the combination logic.</param>
internal sealed record RuleTypeDefinition(
    string Key,
    string LabelRo,
    string LabelEn,
    ImmutableArray<string> Targets,
    string? FixedStrength,
    ImmutableArray<RuleField> Fields,
    bool IsTemporal,
    Func<JsonElement, RuleParameters> Map)
{
    /// <summary>The parameters of a validated <c>params</c> object in the typed form of the combination logic.</summary>
    /// <remarks>The object must have passed <see cref="RuleParameterValidators.Validate"/>.</remarks>
    public RuleParameters ToScheduling(JsonElement parameters) => Map(parameters);
}
