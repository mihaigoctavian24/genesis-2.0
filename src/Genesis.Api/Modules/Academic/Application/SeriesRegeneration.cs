using Genesis.Scheduling.Model;

namespace Genesis.Api.Modules.Academic.Application;

/// <summary>A meeting series of a section as it is stored.</summary>
/// <param name="Ordinal">The series' ordinal in its section.</param>
/// <param name="Pattern">One of the <c>SeriesPatterns</c>.</param>
/// <param name="Parity">One of the <c>Parities</c>.</param>
/// <param name="Mask">The weeks of a custom series; null for the other patterns.</param>
/// <param name="DurationMinutes">Length of one session.</param>
/// <param name="Retired">Whether the series was retired; a retired series is not part of the section's timetable.</param>
internal sealed record ExistingSeries(int Ordinal, string Pattern, string Parity, WeekMask? Mask, int DurationMinutes, bool Retired = false);

/// <summary>A meeting series a derivation wants a section to have.</summary>
/// <param name="Ordinal">The series' ordinal in its section.</param>
/// <param name="Pattern">One of the <c>SeriesPatterns</c>.</param>
/// <param name="Parity">One of the <c>Parities</c>.</param>
/// <param name="Mask">The weeks of a custom series; null for the other patterns.</param>
/// <param name="DurationMinutes">Length of one session.</param>
internal sealed record PlannedSeries(int Ordinal, string Pattern, string Parity, WeekMask? Mask, int DurationMinutes);

/// <summary>A series of the same ordinal whose fields change.</summary>
/// <param name="Old">The stored series.</param>
/// <param name="New">The series it becomes; the row and its identity stay.</param>
internal sealed record SeriesUpdate(ExistingSeries Old, PlannedSeries New);

/// <summary>A series the section does not have as an active one.</summary>
/// <param name="Series">The series to have.</param>
/// <param name="Revives">True when a retired series of the same ordinal takes the values and becomes active again, so the ordinal stays one row.</param>
internal sealed record SeriesAddition(PlannedSeries Series, bool Revives);

/// <summary>What one section's series need so they equal the derivation.</summary>
/// <param name="Kept">Ordinals whose series already have the derived values.</param>
/// <param name="Updated">Series of the same ordinal that change in place.</param>
/// <param name="Added">Series that are new, in ordinal order.</param>
/// <param name="Removed">Ordinals of active series the derivation no longer has, in ordinal order.</param>
/// <param name="Conflicts">The removed ordinals that placements or sessions still refer to; the plan cannot be applied while there are any.</param>
internal sealed record RegenerationPlan(
    IReadOnlyList<int> Kept,
    IReadOnlyList<SeriesUpdate> Updated,
    IReadOnlyList<SeriesAddition> Added,
    IReadOnlyList<int> Removed,
    IReadOnlyList<int> Conflicts)
{
    /// <summary>True when applying the plan would not delete a series something refers to.</summary>
    public bool CanApply => Conflicts.Count == 0;

    /// <summary>True when the section's series already equal the derivation.</summary>
    public bool IsUnchanged => Updated.Count == 0 && Added.Count == 0 && Removed.Count == 0;
}

/// <summary>
/// Matches the series of a section to a new derivation by ordinal (D-21, SRS-ACA-10): the same ordinal is updated in place so its
/// identity, and everything placed on it, stays; a new ordinal is inserted; an ordinal the derivation no longer has is removed.
/// Pure: it reads and writes nothing.
/// </summary>
internal static class SeriesRegeneration
{
    /// <summary>
    /// Plans the change from <paramref name="existing"/> to <paramref name="derived"/>. <paramref name="placedOrdinals"/> are the
    /// ordinals something refers to; removing one of them is reported as a conflict.
    /// </summary>
    public static RegenerationPlan Plan(
        IReadOnlyList<ExistingSeries> existing,
        IReadOnlyList<PlannedSeries> derived,
        IReadOnlySet<int> placedOrdinals)
    {
        ArgumentNullException.ThrowIfNull(existing);
        ArgumentNullException.ThrowIfNull(derived);
        ArgumentNullException.ThrowIfNull(placedOrdinals);

        var byOrdinal = existing.ToDictionary(e => e.Ordinal);
        var kept = new List<int>();
        var updated = new List<SeriesUpdate>();
        var added = new List<SeriesAddition>();
        foreach (var series in derived.OrderBy(d => d.Ordinal))
        {
            if (!byOrdinal.TryGetValue(series.Ordinal, out var row))
            {
                added.Add(new SeriesAddition(series, false));
            }
            else if (row.Retired)
            {
                added.Add(new SeriesAddition(series, true));
            }
            else if (Same(row, series))
            {
                kept.Add(series.Ordinal);
            }
            else
            {
                updated.Add(new SeriesUpdate(row, series));
            }
        }

        var wanted = derived.Select(d => d.Ordinal).ToHashSet();
        var removed = existing.Where(e => !e.Retired && !wanted.Contains(e.Ordinal)).Select(e => e.Ordinal).Order().ToList();
        var conflicts = removed.Where(placedOrdinals.Contains).ToList();
        return new RegenerationPlan(kept, updated, added, removed, conflicts);
    }

    private static bool Same(ExistingSeries row, PlannedSeries series) =>
        row.Pattern == series.Pattern && row.Parity == series.Parity && row.Mask == series.Mask && row.DurationMinutes == series.DurationMinutes;
}
