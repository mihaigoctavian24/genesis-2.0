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

/// <summary>
/// The contradiction kinds the detector reports. <c>fixed_day</c> means "only on these days" (docs/03 §7, the engine domain
/// D_s of P10): the fixed-day sets of a target intersect, and a day limit is never in contradiction with them, because the
/// target can always be held on fewer of the allowed days.
/// </summary>
public static class RuleContradictionKinds
{
    /// <summary>Every day the fixed-day rules allow is a day off or a free day of another rule.</summary>
    public const string FixedDayVsDayOff = "fixed_day_vs_day_off";

    /// <summary>Fixed-day rules whose allowed days share no day.</summary>
    public const string DisjointFixedDays = "disjoint_fixed_days";

    /// <summary>Allowed windows of one day that share no minute.</summary>
    public const string DisjointAllowedWindows = "disjoint_allowed_windows";

    /// <summary>An allowed window set for a named day that blocked windows cover entirely.</summary>
    public const string AllowedWindowBlocked = "allowed_window_blocked";

    /// <summary>Every kind, in the order the detector sorts by.</summary>
    public static IReadOnlyList<string> All { get; } = [AllowedWindowBlocked, DisjointAllowedWindows, DisjointFixedDays, FixedDayVsDayOff];
}

/// <summary>A rule target in the hierarchy the detector expands: a kind (teacher, faculty, program, group, component, section) and an identity.</summary>
/// <param name="Kind">The target kind.</param>
/// <param name="Id">The target identity.</param>
public readonly record struct RuleTarget(string Kind, Guid Id);
