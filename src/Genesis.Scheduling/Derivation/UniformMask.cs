using Genesis.Scheduling.Model;

namespace Genesis.Scheduling.Derivation;

/// <summary>The uniform mask of case C (P10 §4.4): q weeks spread evenly over the ordered weeks of the period.</summary>
public static class UniformMask
{
    /// <summary>
    /// Picks q of the period's W weeks at index (2·i·(W−1) + (q−1)) / (2·(q−1)) for i in 0..q−1
    /// (integer division, round half away from zero); q = 1 picks the first week.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">q is not within 1..period.Count.</exception>
    public static WeekMask Spread(WeekMask period, int q)
    {
        var weeks = period.Weeks().ToArray();
        ArgumentOutOfRangeException.ThrowIfLessThan(q, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(q, weeks.Length);
        if (q == 1)
        {
            return WeekMask.FromWeek(weeks[0]);
        }

        var span = weeks.Length - 1;
        var bits = 0UL;
        for (var i = 0; i < q; i++)
        {
            var index = ((2 * i * span) + (q - 1)) / (2 * (q - 1));
            bits |= WeekMask.FromWeek(weeks[index]).Bits;
        }

        return new WeekMask(bits);
    }
}
