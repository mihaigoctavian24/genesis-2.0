using System.Collections.Immutable;

namespace Genesis.Scheduling.Rules;

/// <summary>A hard contradiction between rules of one effective target (BR-25).</summary>
/// <param name="Kind">Contradiction kind; see <see cref="RuleContradictionKinds"/>.</param>
/// <param name="RuleIds">The rules involved, sorted.</param>
/// <param name="OwnerFacultyIds">The faculties that own those rules, sorted and distinct.</param>
/// <remarks>Equality compares the lists element by element, not by array reference.</remarks>
public sealed record RuleContradiction(string Kind, ImmutableArray<Guid> RuleIds, ImmutableArray<Guid> OwnerFacultyIds)
{
    /// <inheritdoc />
    public bool Equals(RuleContradiction? other) =>
        other is not null && Kind == other.Kind
        && RuleIds.AsSpan().SequenceEqual(other.RuleIds.AsSpan())
        && OwnerFacultyIds.AsSpan().SequenceEqual(other.OwnerFacultyIds.AsSpan());

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Kind, RuleIds.Length, OwnerFacultyIds.Length);
}

/// <summary>The contradiction kinds the detector reports.</summary>
public static class RuleContradictionKinds
{
    /// <summary>A fixed day that another rule keeps free.</summary>
    public const string FixedDayVsDayOff = "fixed_day_vs_day_off";

    /// <summary>Allowed windows of one day that share no minute.</summary>
    public const string DisjointAllowedWindows = "disjoint_allowed_windows";

    /// <summary>A day-count limit smaller than the number of fixed days.</summary>
    public const string MaxDaysBelowFixedDays = "max_days_below_fixed_days";
}
