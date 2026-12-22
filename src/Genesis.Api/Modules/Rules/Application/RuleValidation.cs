using System.Globalization;
using System.Text.Json;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Rules.Domain;
using Genesis.Api.Modules.Rules.Public;
using Genesis.Contracts.Rules;

namespace Genesis.Api.Modules.Rules.Application;

/// <summary>A rule's fields after the checks that need nothing but the catalog.</summary>
/// <param name="Type">The type of the rule.</param>
/// <param name="TargetKind">The kind of target, one the type accepts.</param>
/// <param name="Strength"><c>hard</c> or <c>soft</c>.</param>
/// <param name="Weight">Null for a hard rule, 1 to 1000 for a soft one.</param>
/// <param name="Params">The parameters, which passed the validators of the type; undefined when a change left them alone.</param>
/// <param name="ParamsJson">The parameters in the compact form that is stored; empty when a change left them alone.</param>
/// <param name="Note">The trimmed note, or null.</param>
internal sealed record ValidRule(RuleTypeDefinition Type, string TargetKind, string Strength, int? Weight, JsonElement Params, string ParamsJson, string? Note);

/// <summary>The field checks of the Rules bodies, shared by the API and the import, and the refusals they answer with.</summary>
internal static class RuleValidation
{
    private const int MaxParamsBytes = 8 * 1024;

    /// <summary>The checks of a create body that need nothing but the catalog: type, target kind, strength, weight, note and parameters.</summary>
    public static RulesResult<ValidRule> CheckCreate(RuleCreate body)
    {
        ArgumentNullException.ThrowIfNull(body);

        var type = RuleTypeCatalog.Find(body.RuleType);
        if (type is null)
        {
            return Failed(ErrorCodes.RulesTypeInvalid, "ruleType", "The rule type is not in the catalog; GET /rule-types lists them.", "The rule type is not valid.");
        }

        if (!RuleTargetKinds.All.Contains(body.TargetKind, StringComparer.Ordinal) || !type.Targets.Contains(body.TargetKind, StringComparer.Ordinal))
        {
            return Failed(
                ErrorCodes.RulesTypeInvalid,
                "targetKind",
                $"The type {type.Key} is for: {string.Join(", ", type.Targets)}.",
                "The rule type does not accept this kind of target.");
        }

        var strength = body.Strength ?? type.FixedStrength ?? RuleStrengths.Hard;
        return CheckFields(type, body.TargetKind, strength, body.Weight, body.Params, body.Note);
    }

    /// <summary>The checks of the fields a change leaves: the same as a create, for the stored type and target kind.</summary>
    public static RulesResult<ValidRule> CheckFields(RuleTypeDefinition type, string targetKind, string strength, int? weight, JsonElement? parameters, string? note)
    {
        ArgumentNullException.ThrowIfNull(type);

        if (!RuleStrengths.All.Contains(strength, StringComparer.Ordinal))
        {
            return Failed(ErrorCodes.ValidationFailed, "strength", "Use hard or soft.", "The strength is not valid.");
        }

        if (RuleParameterValidators.CheckStrength(type, strength) is { } fixedStrength)
        {
            return Failed(ErrorCodes.RulesStrengthFixed, fixedStrength.Path, fixedStrength.Message, "The strength is not the one the rule type fixes.");
        }

        if (strength == RuleStrengths.Hard && weight is not null)
        {
            return Failed(ErrorCodes.RulesWeightInvalid, "weight", "A hard rule has no weight.", "The weight is not valid.");
        }

        if (strength == RuleStrengths.Soft && weight is not (>= 1 and <= SchedulingRule.MaxWeight))
        {
            return Failed(ErrorCodes.RulesWeightInvalid, "weight", "A soft rule has a weight from 1 to 1000.", "The weight is not valid.");
        }

        var errors = new Dictionary<string, string[]>();
        var cleaned = Note(note, errors);
        if (errors.Count > 0)
        {
            return RulesResult.Failed<ValidRule>(Invalid(ErrorCodes.ValidationFailed, errors, "The note is not valid."));
        }

        if (parameters is not { } given)
        {
            // A change that leaves the parameters alone keeps the stored ones, which are not checked again.
            return RulesResult.Success(new ValidRule(type, targetKind, strength, weight, default, string.Empty, cleaned));
        }

        if (given.ValueKind == JsonValueKind.Undefined || given.GetRawText().Length > MaxParamsBytes)
        {
            return Failed(ErrorCodes.RulesParamsInvalid, "params", "The parameters are a JSON object of at most 8 KB.", "The parameters are not valid.");
        }

        var issues = RuleParameterValidators.Validate(type, given);
        if (issues.Count > 0)
        {
            foreach (var issue in issues)
            {
                errors[issue.Path] = [issue.Message];
            }

            var code = issues.Any(i => i.Code == RuleIssueCodes.UnknownMember) && issues.All(i => i.Code == RuleIssueCodes.UnknownMember)
                ? ErrorCodes.RulesParamsUnknownMember
                : ErrorCodes.RulesParamsInvalid;
            return RulesResult.Failed<ValidRule>(Invalid(code, errors, "The parameters do not fit the rule type."));
        }

        return RulesResult.Success(new ValidRule(type, targetKind, strength, weight, given.Clone(), JsonSerializer.Serialize(given), cleaned));
    }

    /// <summary>The trimmed note, or null for an empty one; an error under <c>note</c> when it is too long or has a control character other than a line break or a tab.</summary>
    public static string? Note(string? value, Dictionary<string, string[]> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);

        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        if (trimmed.Length > SchedulingRule.MaxNoteLength || trimmed.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t')))
        {
            errors["note"] = [string.Create(CultureInfo.InvariantCulture, $"A note has at most {SchedulingRule.MaxNoteLength} characters and no control characters.")];
            return null;
        }

        return trimmed;
    }

    public static RulesFailure Invalid(string code, Dictionary<string, string[]> errors, string detail) =>
        new(StatusCodes.Status422UnprocessableEntity, code, detail, errors);

    public static RulesResult<T> InvalidResult<T>(string code, Dictionary<string, string[]> errors, string detail) =>
        RulesResult.Failed<T>(Invalid(code, errors, detail));

    public static RulesResult<T> NotFound<T>(string what) =>
        RulesResult.Failed<T>(StatusCodes.Status404NotFound, ErrorCodes.NotFound, $"The {what} does not exist.");

    public static RulesFailure Forbidden(string detail) => new(StatusCodes.Status403Forbidden, ErrorCodes.Forbidden, detail);

    private static RulesResult<ValidRule> Failed(string code, string field, string message, string detail) =>
        RulesResult.Failed<ValidRule>(Invalid(code, new Dictionary<string, string[]> { [field] = [message] }, detail));
}
