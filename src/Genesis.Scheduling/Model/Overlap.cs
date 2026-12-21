using Genesis.Scheduling.Time;

namespace Genesis.Scheduling.Model;

/// <summary>The conflict predicate and its severity (P10 equations P10.5 and P10.6).</summary>
public static class Overlap
{
    /// <summary>
    /// Two meetings conflict when they fall on the same ISO day (1..7), their minute intervals overlap
    /// and their week masks share at least one week.
    /// </summary>
    public static bool Conflicts(int isoDayA, MinuteInterval a, WeekMask maskA, int isoDayB, MinuteInterval b, WeekMask maskB)
    {
        ValidateDay(isoDayA);
        ValidateDay(isoDayB);
        return isoDayA == isoDayB && a.Overlaps(b) && maskA.Overlaps(maskB);
    }

    /// <summary>Number of weeks the two masks share.</summary>
    public static int Severity(WeekMask a, WeekMask b) => (a & b).Count;

    private static void ValidateDay(int isoDay)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(isoDay, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(isoDay, 7);
    }
}
