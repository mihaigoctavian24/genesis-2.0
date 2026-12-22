using System.Globalization;
using System.Text.Json;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Modules.Rules.Domain;
using Genesis.Contracts.Rules;
using Genesis.Scheduling.Rules;

namespace Genesis.Api.Modules.Rules.Application;

/// <summary>The mapping of rule rows and of the combination to their API form.</summary>
internal static class RuleViews
{
    private static readonly JsonDocumentOptions ParseOptions = new() { MaxDepth = 16 };

    /// <summary>The tag of one rule row.</summary>
    public static string Tag(SchedulingRule rule) => ConcurrencyHeaders.ForRow(rule.Id, rule.Version);

    /// <summary>The rule in its API form.</summary>
    public static RuleDto ToDto(SchedulingRule rule, bool targetMissing, IReadOnlyList<RuleContradictionDto> contradictions)
    {
        ArgumentNullException.ThrowIfNull(rule);
        return new RuleDto(
            rule.Id,
            rule.SemesterId,
            rule.FacultyId,
            rule.TargetKind,
            rule.TargetId,
            rule.RuleType,
            Params(rule.ParamsJson),
            rule.Strength,
            rule.Weight,
            rule.IsActive,
            rule.Note,
            targetMissing,
            contradictions);
    }

    /// <summary>The combination of the rules of one target in its API form.</summary>
    public static CombinedConstraintsDto ToDto(CombinedConstraints combined)
    {
        ArgumentNullException.ThrowIfNull(combined);
        return new CombinedConstraintsDto(ToDto(combined.Hard), ToDto(combined.Soft));
    }

    private static ConstraintSetDto ToDto(ConstraintSet set) =>
        new(
            Limit(set.MaxHoursPerDay),
            Limit(set.MaxDays),
            Limit(set.NoGapsOver),
            set.NotBefore is { } notBefore ? new CombinedTimeDto(Clock(notBefore.Value), notBefore.RuleIds) : null,
            [.. set.DaysOff.Select(d => new CombinedDayDto(d.Day, d.RuleIds))],
            [.. set.FixedDays.Select(d => new CombinedDayDto(d.Day, d.RuleIds))],
            [.. set.BlockedWindows.Select(Interval)],
            [.. set.AllowedWindows.Select(Interval)],
            set.FixedDayRuleIds);

    private static CombinedLimitDto? Limit(CombinedLimit? limit) => limit is null ? null : new CombinedLimitDto(limit.Value, limit.RuleIds);

    private static CombinedIntervalDto Interval(CombinedInterval interval) =>
        new(interval.Day, Clock(interval.FromMinute), Clock(interval.ToMinute), interval.IsEmpty, interval.RuleIds);

    private static string Clock(int minutes) => string.Create(CultureInfo.InvariantCulture, $"{minutes / 60:00}:{minutes % 60:00}");

    private static JsonElement Params(string json)
    {
        using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(json) ? "{}" : json, ParseOptions);
        return document.RootElement.Clone();
    }
}
