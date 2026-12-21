using Genesis.Scheduling.Calendar;
using Genesis.Scheduling.Model;
using Genesis.Scheduling.Tests.Generators;
using Genesis.Scheduling.Tests.Infrastructure;

namespace Genesis.Scheduling.Tests.Calendar;

/// <summary>
/// Properties of the week proposal and the week lookup, checked against a day-by-day reference model on generated
/// semester dates (weekend starts and ends, vacations that straddle the bounds).
/// </summary>
public sealed class SRS_CAL_02_WeekProposalPropertyTests
{
    private static bool InVacation(SemesterCase c, DateOnly day) => c.Vacations.Any(v => day >= v.First && day <= v.Last);

    private static bool IsTeachingDay(SemesterCase c, DateOnly day) =>
        day >= c.Start && day <= c.End && day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && !InVacation(c, day);

    private static DateOnly MondayOf(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    private static List<DateOnly> ModelMondays(SemesterCase c)
    {
        var mondays = new List<DateOnly>();
        for (var monday = MondayOf(c.Start); monday <= c.End; monday = monday.AddDays(7))
        {
            if (Enumerable.Range(0, 5).Any(i => IsTeachingDay(c, monday.AddDays(i))))
            {
                mondays.Add(monday);
            }
        }

        return mondays;
    }

    private static WeekProposalResult Propose(SemesterCase c) => WeekProposal.Propose(c.Start, c.End, c.Vacations);

    [GenesisProperty]
    public bool SRS_CAL_02_the_proposal_matches_the_day_by_day_model(SemesterCase c)
    {
        var expected = ModelMondays(c);
        var result = Propose(c);

        if (expected.Count == 0)
        {
            return result.Status == WeekProposalStatus.InvalidInput;
        }

        if (expected.Count > WeekMask.MaxWeeks)
        {
            return result.Status == WeekProposalStatus.TooManyWeeks;
        }

        var expectedNoTeaching = expected
            .SelectMany(monday => Enumerable.Range(0, 7).Select(i => monday.AddDays(i)))
            .Where(day => day >= c.Start && day <= c.End && InVacation(c, day));

        return result.Status == WeekProposalStatus.Ok
            && result.Weeks.Select(w => w.Monday).SequenceEqual(expected)
            && result.Weeks.Select(w => w.WeekNo).SequenceEqual(Enumerable.Range(1, expected.Count))
            && result.NoTeachingDays.SequenceEqual(expectedNoTeaching);
    }

    [GenesisProperty]
    public bool SRS_CAL_02_week_one_has_a_teaching_weekday_inside_the_semester(SemesterCase c)
    {
        var result = Propose(c);
        return result.Status != WeekProposalStatus.Ok
            || Enumerable.Range(0, 5).Any(i => IsTeachingDay(c, result.Weeks[0].Monday.AddDays(i)));
    }

    [GenesisProperty]
    public bool SRS_CAL_02_mondays_are_mondays_and_strictly_increasing(SemesterCase c)
    {
        var weeks = Propose(c).Weeks;
        return weeks.All(w => w.Monday.DayOfWeek == DayOfWeek.Monday)
            && weeks.Zip(weeks.Skip(1)).All(pair => pair.First.Monday < pair.Second.Monday)
            && SemesterWeeks.ValidateMondays([.. weeks.Select(w => w.Monday)], c.Start, c.End).Count == (weeks.IsEmpty ? 1 : 0);
    }

    [GenesisProperty]
    public bool SRS_CAL_02_no_teaching_days_lie_inside_the_semester_and_its_kept_weeks(SemesterCase c)
    {
        var result = Propose(c);
        if (result.Status != WeekProposalStatus.Ok)
        {
            return result.NoTeachingDays.IsEmpty;
        }

        var weeks = new SemesterWeeks(result.Weeks, c.Start, c.End);
        return result.NoTeachingDays.All(day => day >= c.Start && day <= c.End && weeks.WeekOf(day) is not null)
            && result.NoTeachingDays.Zip(result.NoTeachingDays.Skip(1)).All(pair => pair.First < pair.Second);
    }

    [GenesisProperty]
    public bool SRS_CAL_06_holiday_mask_closes_exactly_the_out_of_semester_and_no_teaching_days(SemesterCase c)
    {
        var result = Propose(c);
        if (result.Status != WeekProposalStatus.Ok)
        {
            return true;
        }

        var weeks = new SemesterWeeks(result.Weeks, c.Start, c.End);
        CalendarDay[] days = [.. result.NoTeachingDays.Select(day => new CalendarDay(day, CalendarDay.NoTeaching, null))];
        for (var isoDay = 1; isoDay <= 7; isoDay++)
        {
            var expected = WeekMask.FromWeeks(result.Weeks
                .Where(w => w.Monday.AddDays(isoDay - 1) is var day && (day < c.Start || day > c.End || InVacation(c, day)))
                .Select(w => w.WeekNo));
            if (weeks.HolidayMask(isoDay, null, days) != expected)
            {
                return false;
            }
        }

        return true;
    }
}
