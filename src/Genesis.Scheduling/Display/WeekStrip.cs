using System.Collections.Immutable;
using Genesis.Scheduling.Calendar;
using Genesis.Scheduling.Model;

namespace Genesis.Scheduling.Display;

/// <summary>The week-by-week strip of a mask: one active or inactive cell per week, and the module boundary.</summary>
/// <param name="Cells">One entry per semester week; true when the week is in the mask.</param>
/// <param name="ModuleSeparatorAfter">The week after which the module boundary is drawn, or null.</param>
public sealed record WeekStrip(ImmutableArray<bool> Cells, int? ModuleSeparatorAfter)
{
    /// <summary>Last week of the first module.</summary>
    public const int FirstModuleWeeks = DefaultPeriods.FirstModuleLastWeek;

    /// <summary>
    /// Derives the strip of <paramref name="mask"/> over <paramref name="weekCount"/> weeks.
    /// The module separator follows week 7 only for the periods <c>M1</c> and <c>M2</c> and only when a cell exists after it.
    /// Weeks of the mask after <paramref name="weekCount"/> have no cell; <see cref="HasWeeksOutside"/> tells the caller.
    /// </summary>
    /// <param name="mask">The series mask.</param>
    /// <param name="weekCount">Number of weeks of the semester (1..63).</param>
    /// <param name="periodCode">The delivery period code, or null for the full semester.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="weekCount"/> is outside 1..63.</exception>
    public static WeekStrip Derive(WeekMask mask, int weekCount, string? periodCode)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(weekCount, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(weekCount, WeekMask.MaxWeeks);

        var cells = ImmutableArray.CreateBuilder<bool>(weekCount);
        for (var week = 1; week <= weekCount; week++)
        {
            cells.Add(mask.Contains(week));
        }

        var isModule = periodCode is DefaultPeriods.FirstModule or DefaultPeriods.SecondModule;
        return new WeekStrip(cells.MoveToImmutable(), isModule && weekCount > FirstModuleWeeks ? FirstModuleWeeks : null);
    }

    /// <summary>
    /// True when the mask holds a week after <paramref name="weekCount"/>, which the strip cannot show; this happens
    /// when the semester's week count shrinks after the mask was saved.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="weekCount"/> is outside 1..63.</exception>
    public static bool HasWeeksOutside(WeekMask mask, int weekCount)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(weekCount, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(weekCount, WeekMask.MaxWeeks);
        return !mask.Except(WeekMask.Range(1, weekCount)).IsEmpty;
    }
}
