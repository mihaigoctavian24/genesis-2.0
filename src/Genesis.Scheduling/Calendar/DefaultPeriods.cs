using Genesis.Scheduling.Model;

namespace Genesis.Scheduling.Calendar;

/// <summary>A default delivery period of a semester: a code, the weeks it covers and their bounds.</summary>
public readonly record struct DefaultPeriod(string Code, WeekMask Mask, int FirstWeek, int LastWeek);

/// <summary>The delivery periods every semester starts with: FULL, first half M1 and, from eight weeks on, second half M2.</summary>
public static class DefaultPeriods
{
    /// <summary>Code of the whole semester.</summary>
    public const string Full = "FULL";

    /// <summary>Code of weeks 1..7.</summary>
    public const string FirstModule = "M1";

    /// <summary>Code of weeks 8..14.</summary>
    public const string SecondModule = "M2";

    /// <summary>Last week of the first module M1.</summary>
    public const int FirstModuleLastWeek = 7;

    private const int SecondModuleLastWeek = 14;

    /// <summary>The default periods of a semester with <paramref name="weekCount"/> teaching weeks (1..63).</summary>
    public static IReadOnlyList<DefaultPeriod> For(int weekCount)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(weekCount, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(weekCount, WeekMask.MaxWeeks);

        var periods = new List<DefaultPeriod>(3)
        {
            Make(Full, 1, weekCount),
            Make(FirstModule, 1, Math.Min(FirstModuleLastWeek, weekCount)),
        };

        if (weekCount > FirstModuleLastWeek)
        {
            periods.Add(Make(SecondModule, FirstModuleLastWeek + 1, Math.Min(SecondModuleLastWeek, weekCount)));
        }

        return periods;
    }

    /// <summary>True when the code and mask are exactly the default for a semester of <paramref name="weekCount"/> weeks.</summary>
    public static bool IsDefaultDefinition(string code, WeekMask mask, int weekCount)
    {
        if (weekCount is < 1 or > WeekMask.MaxWeeks)
        {
            return false;
        }

        foreach (var period in For(weekCount))
        {
            if (string.Equals(period.Code, code, StringComparison.Ordinal))
            {
                return period.Mask == mask;
            }
        }

        return false;
    }

    private static DefaultPeriod Make(string code, int first, int last) => new(code, WeekMask.Range(first, last), first, last);
}
