using System.Text.Json;

namespace Genesis.Contracts.Rules;

/// <summary>A rule type of the catalog with the schema of its parameters (<c>GET /rule-types</c>).</summary>
/// <param name="Key">The value of <c>ruleType</c>.</param>
/// <param name="LabelRo">Romanian name.</param>
/// <param name="LabelEn">English name.</param>
/// <param name="Targets">The target kinds the type may be given to.</param>
/// <param name="FixedStrength"><c>hard</c> or <c>soft</c> when the type has only that strength; null when the secretariat chooses.</param>
/// <param name="IsTemporal">True when the type restricts days or times of day, so a write of it returns an impact estimate.</param>
/// <param name="Schema">The JSON schema (draft 2020-12) of the <c>params</c> object.</param>
public sealed record RuleTypeDto(
    string Key,
    string LabelRo,
    string LabelEn,
    IReadOnlyList<string> Targets,
    string? FixedStrength,
    bool IsTemporal,
    JsonElement Schema);
