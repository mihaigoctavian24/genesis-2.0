using System.Collections.Immutable;
using System.Globalization;
using System.Text;

namespace Genesis.Scheduling.Rules;

/// <summary>A combined numeric value and the rules that contribute to it (sorted).</summary>
public sealed record CombinedLimit(int Value, ImmutableArray<Guid> RuleIds);

/// <summary>A day marked by the union of day sets, with the rules that mark it (sorted).</summary>
public sealed record CombinedDay(int Day, ImmutableArray<Guid> RuleIds);

/// <summary>A minute interval [From, To) of one day, with the rules behind it (sorted). An empty allowed interval is (0, 0).</summary>
public sealed record CombinedInterval(int Day, int FromMinute, int ToMinute, ImmutableArray<Guid> RuleIds)
{
    /// <summary>True when the interval holds no minute.</summary>
    public bool IsEmpty => ToMinute <= FromMinute;
}

/// <summary>
/// The combination of the rules of one strength (BR-24): limits take the minimum, days off and blocked windows the union,
/// allowed windows and fixed (allowed) days the intersection, not_before the latest hour. Collections are sorted, so the value is canonical.
/// </summary>
/// <remarks>Equality compares the content, not the array references.</remarks>
public sealed record ConstraintSet
{
    /// <summary>The neutral set: no constraint at all.</summary>
    public static ConstraintSet Empty { get; } = new();

    /// <summary>Minimum of the hour limits.</summary>
    public CombinedLimit? MaxHoursPerDay { get; init; }

    /// <summary>Minimum of the day-count limits.</summary>
    public CombinedLimit? MaxDays { get; init; }

    /// <summary>Minimum of the gap limits.</summary>
    public CombinedLimit? NoGapsOver { get; init; }

    /// <summary>Latest of the earliest-start hours.</summary>
    public CombinedLimit? NotBefore { get; init; }

    /// <summary>Union of day_off and free_day, sorted by day.</summary>
    public ImmutableArray<CombinedDay> DaysOff { get; init; } = [];

    /// <summary>
    /// The days the fixed-day rules allow: the intersection of their day sets ("only on these days"), sorted by day; each day
    /// carries every fixed-day rule. Empty with a non-empty <see cref="FixedDayRuleIds"/> means no day is left.
    /// </summary>
    public ImmutableArray<CombinedDay> FixedDays { get; init; } = [];

    /// <summary>The fixed-day rules that constrain the days, sorted; empty when no fixed-day rule applies.</summary>
    public ImmutableArray<Guid> FixedDayRuleIds { get; init; } = [];

    /// <summary>Union of blocked windows per day, overlapping or touching ones merged, sorted by day then start.</summary>
    public ImmutableArray<CombinedInterval> BlockedWindows { get; init; } = [];

    /// <summary>Intersection of allowed windows per constrained day, sorted by day; days without an allowed window are unconstrained.</summary>
    public ImmutableArray<CombinedInterval> AllowedWindows { get; init; } = [];

    /// <inheritdoc />
    public bool Equals(ConstraintSet? other) => other is not null && Canonical() == other.Canonical();

    /// <inheritdoc />
    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Canonical());

    private string Canonical()
    {
        var text = new StringBuilder();
        Limit(text, "h", MaxHoursPerDay);
        Limit(text, "d", MaxDays);
        Limit(text, "g", NoGapsOver);
        Limit(text, "n", NotBefore);
        foreach (var day in DaysOff)
        {
            text.Append(CultureInfo.InvariantCulture, $"o{day.Day}[{Ids(day.RuleIds)}];");
        }

        foreach (var day in FixedDays)
        {
            text.Append(CultureInfo.InvariantCulture, $"f{day.Day}[{Ids(day.RuleIds)}];");
        }

        if (!FixedDayRuleIds.IsEmpty)
        {
            text.Append(CultureInfo.InvariantCulture, $"F[{Ids(FixedDayRuleIds)}];");
        }

        foreach (var window in BlockedWindows)
        {
            text.Append(CultureInfo.InvariantCulture, $"b{window.Day}:{window.FromMinute}-{window.ToMinute}[{Ids(window.RuleIds)}];");
        }

        foreach (var window in AllowedWindows)
        {
            text.Append(CultureInfo.InvariantCulture, $"a{window.Day}:{window.FromMinute}-{window.ToMinute}[{Ids(window.RuleIds)}];");
        }

        return text.ToString();
    }

    private static void Limit(StringBuilder text, string key, CombinedLimit? limit)
    {
        if (limit is not null)
        {
            text.Append(CultureInfo.InvariantCulture, $"{key}{limit.Value}[{Ids(limit.RuleIds)}];");
        }
    }

    private static string Ids(ImmutableArray<Guid> ids) => string.Join(',', ids);
}

/// <summary>The combined constraints of one effective target, hard and soft kept apart.</summary>
/// <param name="Hard">Combination of the hard rules.</param>
/// <param name="Soft">Combination of the soft rules.</param>
public sealed record CombinedConstraints(ConstraintSet Hard, ConstraintSet Soft);
