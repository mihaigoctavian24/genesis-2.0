using System.Globalization;
using Genesis.Scheduling.Model;

namespace Genesis.Scheduling.Calendar;

/// <summary>The teaching weeks of one semester: lookup of the week of a date and the holiday mask of a weekday.</summary>
public sealed class SemesterWeeks
{
    private const int WeekDays = 7;
    private readonly int[] _mondays;
    private readonly int _start;
    private readonly int _end;

    /// <summary>
    /// Builds the lookup from weeks numbered 1..N in increasing order of Monday, for the semester
    /// [<paramref name="semesterStart"/>, <paramref name="semesterEnd"/>].
    /// </summary>
    /// <exception cref="ArgumentException">
    /// The weeks are not numbered 1..N, exceed 63, or their Mondays are not Mondays in strictly increasing order.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="semesterEnd"/> is before <paramref name="semesterStart"/>.</exception>
    public SemesterWeeks(IReadOnlyList<ProposedWeek> weeks, DateOnly semesterStart, DateOnly semesterEnd)
    {
        ArgumentNullException.ThrowIfNull(weeks);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(semesterStart, semesterEnd);
        _start = semesterStart.DayNumber;
        _end = semesterEnd.DayNumber;
        if (weeks.Count > WeekMask.MaxWeeks)
        {
            throw new ArgumentException($"A semester has at most {WeekMask.MaxWeeks.ToString(CultureInfo.InvariantCulture)} weeks.", nameof(weeks));
        }

        _mondays = new int[weeks.Count];
        for (var i = 0; i < weeks.Count; i++)
        {
            var label = $"weeks[{i.ToString(CultureInfo.InvariantCulture)}]";
            if (weeks[i].WeekNo != i + 1)
            {
                throw new ArgumentException($"{label} must be week {(i + 1).ToString(CultureInfo.InvariantCulture)}.", nameof(weeks));
            }

            if (weeks[i].Monday.DayOfWeek != DayOfWeek.Monday)
            {
                throw new ArgumentException($"{label}: {Format(weeks[i].Monday)} is not a Monday.", nameof(weeks));
            }

            if (i > 0 && weeks[i].Monday <= weeks[i - 1].Monday)
            {
                throw new ArgumentException($"{label}: {Format(weeks[i].Monday)} must be after {Format(weeks[i - 1].Monday)}.", nameof(weeks));
            }

            _mondays[i] = weeks[i].Monday.DayNumber;
        }
    }

    /// <summary>Number of teaching weeks.</summary>
    public int Count => _mondays.Length;

    /// <summary>Weeks 1..N.</summary>
    public WeekMask All => Count == 0 ? WeekMask.Empty : WeekMask.Range(1, Count);

    /// <summary>The teaching week that contains the date (Monday to Sunday), or null for a date outside every kept week.</summary>
    public int? WeekOf(DateOnly date)
    {
        var day = date.DayNumber;
        for (var i = 0; i < _mondays.Length; i++)
        {
            if (day >= _mondays[i] && day < _mondays[i] + WeekDays)
            {
                return i + 1;
            }
        }

        return null;
    }

    /// <summary>
    /// The weeks in which the ISO weekday is closed: a holiday or a no-teaching day, either global or for
    /// <paramref name="facultyId"/> (P10.3, H_d), or a day of a partial first or last week that falls outside the
    /// semester dates. Makeup days are not considered.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="isoDay"/> is outside 1..7.</exception>
    public WeekMask HolidayMask(int isoDay, Guid? facultyId, IEnumerable<CalendarDay> days)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(isoDay, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(isoDay, WeekDays);
        ArgumentNullException.ThrowIfNull(days);
        var mask = WeekMask.Empty;
        for (var i = 0; i < _mondays.Length; i++)
        {
            var day = _mondays[i] + isoDay - 1;
            if (day < _start || day > _end)
            {
                mask |= WeekMask.FromWeek(i + 1);
            }
        }

        foreach (var calendarDay in days)
        {
            var closes = calendarDay.Kind is CalendarDay.Holiday or CalendarDay.NoTeaching;
            var applies = calendarDay.FacultyId is null || calendarDay.FacultyId == facultyId;
            if (closes && applies && IsoDay(calendarDay.Day) == isoDay && WeekOf(calendarDay.Day) is { } week)
            {
                mask |= WeekMask.FromWeek(week);
            }
        }

        return mask;
    }

    /// <summary>
    /// Checks the Mondays an SG supplies for a semester: each is a Monday, strictly increasing, each week
    /// touches the semester dates, and there are 1..63 of them. One message per problem, naming the index.
    /// </summary>
    public static IReadOnlyList<string> ValidateMondays(IReadOnlyList<DateOnly> mondays, DateOnly semesterStart, DateOnly semesterEnd)
    {
        ArgumentNullException.ThrowIfNull(mondays);
        var errors = new List<string>();

        if (semesterEnd < semesterStart)
        {
            errors.Add("semesterEnd: must not be before semesterStart");
        }

        if (mondays.Count is < 1 or > WeekMask.MaxWeeks)
        {
            errors.Add($"mondays: {mondays.Count.ToString(CultureInfo.InvariantCulture)} weeks given, expected between 1 and {WeekMask.MaxWeeks.ToString(CultureInfo.InvariantCulture)}");
            return errors;
        }

        for (var i = 0; i < mondays.Count; i++)
        {
            var label = $"mondays[{i.ToString(CultureInfo.InvariantCulture)}]";
            var monday = mondays[i];
            if (monday.DayOfWeek != DayOfWeek.Monday)
            {
                errors.Add($"{label}: {Format(monday)} is not a Monday");
            }

            if (i > 0 && monday <= mondays[i - 1])
            {
                errors.Add($"{label}: {Format(monday)} must be after {Format(mondays[i - 1])}");
            }

            if (monday.DayNumber + WeekDays - 1 < semesterStart.DayNumber || monday > semesterEnd)
            {
                errors.Add($"{label}: the week of {Format(monday)} is outside the semester");
            }
        }

        return errors;
    }

    private static int IsoDay(DateOnly date) => date.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)date.DayOfWeek;

    private static string Format(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
