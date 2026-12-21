using Genesis.Scheduling.Model;

namespace Genesis.Scheduling.Display;

/// <summary>
/// The semantic code of a recurrence badge: kind, parity, period and week count, with no translated text.
/// </summary>
/// <param name="Kind">Badge kind.</param>
/// <param name="Parity"><c>odd</c> or <c>even</c> for a biweekly badge, otherwise null.</param>
/// <param name="Period">Delivery period code; null for the full semester, and for single and custom badges.</param>
/// <param name="WeekCount">Number of weeks in the mask.</param>
/// <param name="SingleWeek">The week of a single badge, otherwise null.</param>
/// <param name="Doubled">True for a weekly or biweekly badge of the second or later meeting of the week.</param>
public sealed record RecurrenceBadge(BadgeKind Kind, string? Parity, string? Period, int WeekCount, int? SingleWeek, bool Doubled)
{
    /// <summary>Parity code of the odd didactic weeks.</summary>
    public const string OddParity = "odd";

    /// <summary>Parity code of the even didactic weeks.</summary>
    public const string EvenParity = "even";

    /// <summary>
    /// Derives the badge of a series mask within its delivery period (Algorithm P11.1).
    /// A single week is checked first; an empty mask or a mask outside the period is custom.
    /// </summary>
    /// <param name="mask">The series mask.</param>
    /// <param name="periodMask">The delivery period mask.</param>
    /// <param name="periodCode">The period code, or null for the full semester.</param>
    /// <param name="meetingsPerWeek">Index of the series within the week for the same group (1, 2, ...).</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="meetingsPerWeek"/> is less than 1.</exception>
    public static RecurrenceBadge Derive(WeekMask mask, WeekMask periodMask, string? periodCode, int meetingsPerWeek)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(meetingsPerWeek, 1);
        var count = mask.Count;
        if (count == 1)
        {
            return new RecurrenceBadge(BadgeKind.Single, null, null, 1, mask.FirstWeek, false);
        }

        if (count == 0 || !mask.IsSubsetOf(periodMask))
        {
            return Custom(count);
        }

        var doubled = meetingsPerWeek >= 2;
        if (mask == periodMask)
        {
            return new RecurrenceBadge(BadgeKind.Weekly, null, periodCode, count, null, doubled);
        }

        if (mask == periodMask.And(WeekMask.Odd(WeekMask.MaxWeeks)))
        {
            return new RecurrenceBadge(BadgeKind.Biweekly, OddParity, periodCode, count, null, doubled);
        }

        if (mask == periodMask.And(WeekMask.Even(WeekMask.MaxWeeks)))
        {
            return new RecurrenceBadge(BadgeKind.Biweekly, EvenParity, periodCode, count, null, doubled);
        }

        return Custom(count);
    }

    private static RecurrenceBadge Custom(int count) => new(BadgeKind.Custom, null, null, count, null, false);
}
