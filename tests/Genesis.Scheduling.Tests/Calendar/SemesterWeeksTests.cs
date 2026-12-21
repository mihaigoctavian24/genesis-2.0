using Genesis.Scheduling.Calendar;
using Genesis.Scheduling.Model;

namespace Genesis.Scheduling.Tests.Calendar;

public sealed class SemesterWeeksTests
{
    private static readonly Guid FacultyA = Guid.Parse("00000000-0000-0000-0000-00000000000a");
    private static readonly Guid FacultyB = Guid.Parse("00000000-0000-0000-0000-00000000000b");

    private static SemesterWeeks Semester()
    {
        var start = new DateOnly(2026, 9, 28);
        var end = new DateOnly(2027, 1, 30);
        var result = WeekProposal.Propose(
            start,
            end,
            [new DateRange(new DateOnly(2026, 11, 16), new DateOnly(2026, 11, 20)), new DateRange(new DateOnly(2026, 12, 21), new DateOnly(2027, 1, 10))]);
        return new SemesterWeeks(result.Weeks, start, end);
    }

    private static SemesterWeeks Proposed(DateOnly start, DateOnly end)
    {
        var result = WeekProposal.Propose(start, end, []);
        return new SemesterWeeks(result.Weeks, start, end);
    }

    [Fact]
    public void SRS_CAL_03_the_thursday_of_week_7_belongs_to_week_7() => Semester().WeekOf(new DateOnly(2026, 11, 12)).Should().Be(7);

    [Fact]
    public void SRS_CAL_03_the_whole_monday_to_sunday_span_belongs_to_the_week()
    {
        var semester = Semester();
        semester.WeekOf(new DateOnly(2026, 11, 9)).Should().Be(7);
        semester.WeekOf(new DateOnly(2026, 11, 15)).Should().Be(7);
        semester.WeekOf(new DateOnly(2026, 11, 16)).Should().BeNull();
    }

    [Fact]
    public void SRS_CAL_03_a_day_in_a_skipped_vacation_week_has_no_week() => Semester().WeekOf(new DateOnly(2026, 11, 18)).Should().BeNull();

    [Fact]
    public void SRS_CAL_03_count_and_all_cover_the_proposed_weeks()
    {
        var semester = Semester();
        semester.Count.Should().Be(14);
        semester.All.Bits.Should().Be(0x3FFFUL);
    }

    [Fact]
    public void SRS_CAL_06_a_global_no_teaching_tuesday_hits_week_10_for_every_faculty()
    {
        var semester = Semester();
        var tuesdayOfWeek10 = semester.WeekOf(new DateOnly(2026, 12, 8));
        tuesdayOfWeek10.Should().Be(10);
        CalendarDay[] days = [new(new DateOnly(2026, 12, 8), CalendarDay.NoTeaching, null)];

        semester.HolidayMask(2, FacultyB, days).Should().Be(WeekMask.FromWeek(10));
        semester.HolidayMask(2, null, days).Should().Be(WeekMask.FromWeek(10));
    }

    [Fact]
    public void SRS_CAL_06_a_faculty_a_holiday_leaves_faculty_b_unchanged()
    {
        var semester = Semester();
        var wednesdayOfWeek3 = new DateOnly(2026, 10, 14);
        semester.WeekOf(wednesdayOfWeek3).Should().Be(3);
        CalendarDay[] days = [new(wednesdayOfWeek3, CalendarDay.Holiday, FacultyA)];

        semester.HolidayMask(3, FacultyA, days).Should().Be(WeekMask.FromWeek(3));
        semester.HolidayMask(3, FacultyB, days).Should().Be(WeekMask.Empty);
        semester.HolidayMask(3, null, days).Should().Be(WeekMask.Empty);
    }

    [Fact]
    public void SRS_CAL_06_other_weekdays_makeup_days_and_days_outside_weeks_are_ignored()
    {
        var semester = Semester();
        CalendarDay[] days =
        [
            new(new DateOnly(2026, 10, 14), CalendarDay.Holiday, null),
            new(new DateOnly(2026, 10, 21), CalendarDay.MakeupDay, null),
            new(new DateOnly(2026, 11, 18), CalendarDay.Holiday, null),
        ];

        semester.HolidayMask(3, null, days).Should().Be(WeekMask.FromWeek(3));
        semester.HolidayMask(1, null, days).Should().Be(WeekMask.Empty);
    }

    [Fact]
    public void SRS_CAL_06_a_sunday_holiday_matches_iso_day_7()
    {
        var semester = Semester();
        CalendarDay[] days = [new(new DateOnly(2026, 10, 4), CalendarDay.Holiday, null)];

        semester.HolidayMask(7, null, days).Should().Be(
            WeekMask.FromWeeks([1, 14]),
            because: "Sunday 31 January of week 14 lies after the semester end of Saturday 30 January");
    }

    [Fact]
    public void SRS_CAL_02_the_weekdays_before_a_midweek_start_are_closed_in_week_one()
    {
        var semester = Proposed(new DateOnly(2025, 10, 1), new DateOnly(2025, 10, 26));

        semester.WeekOf(new DateOnly(2025, 9, 29)).Should().Be(1);
        semester.HolidayMask(1, null, []).Should().Be(WeekMask.FromWeek(1), because: "Monday 29 September is before the semester");
        semester.HolidayMask(2, null, []).Should().Be(WeekMask.FromWeek(1), because: "Tuesday 30 September is before the semester");
        semester.HolidayMask(3, null, []).Should().Be(WeekMask.Empty, because: "Wednesday 1 October is the first day");
        semester.HolidayMask(5, null, []).Should().Be(WeekMask.Empty);
    }

    [Fact]
    public void SRS_CAL_02_the_weekdays_after_a_midweek_end_are_closed_in_the_last_week()
    {
        var semester = Proposed(new DateOnly(2025, 9, 29), new DateOnly(2025, 10, 22));

        semester.Count.Should().Be(4);
        semester.HolidayMask(3, null, []).Should().Be(WeekMask.Empty, because: "Wednesday 22 October is the last day");
        semester.HolidayMask(4, null, []).Should().Be(WeekMask.FromWeek(4));
        semester.HolidayMask(5, null, []).Should().Be(WeekMask.FromWeek(4));
        semester.HolidayMask(6, null, []).Should().Be(WeekMask.FromWeek(4));
    }

    [Fact]
    public void SRS_CAL_02_out_of_semester_days_combine_with_calendar_days()
    {
        var semester = Proposed(new DateOnly(2025, 10, 1), new DateOnly(2025, 10, 26));
        CalendarDay[] days = [new(new DateOnly(2025, 10, 13), CalendarDay.Holiday, null)];

        semester.HolidayMask(1, null, days).Should().Be(WeekMask.FromWeeks([1, 3]));
    }

    [Fact]
    public void SRS_CAL_02_semester_bounds_must_be_ordered()
    {
        var act = () => new SemesterWeeks([new ProposedWeek(1, new DateOnly(2026, 9, 28))], new DateOnly(2026, 10, 2), new DateOnly(2026, 10, 1));
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void SRS_CAL_02_weeks_must_be_numbered_from_one()
    {
        var act = () => new SemesterWeeks([new ProposedWeek(2, new DateOnly(2026, 9, 28))], new DateOnly(2026, 9, 28), new DateOnly(2026, 10, 4));
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void SRS_CAL_02_a_week_that_does_not_start_on_a_monday_is_refused()
    {
        var act = () => new SemesterWeeks([new ProposedWeek(1, new DateOnly(2026, 9, 29))], new DateOnly(2026, 9, 28), new DateOnly(2026, 10, 4));
        act.Should().Throw<ArgumentException>().WithMessage("weeks[0]: 2026-09-29 is not a Monday*");
    }

    [Fact]
    public void SRS_CAL_02_overlapping_or_unordered_weeks_are_refused()
    {
        var start = new DateOnly(2026, 9, 28);
        var same = () => new SemesterWeeks([new ProposedWeek(1, start), new ProposedWeek(2, start)], start, start.AddDays(13));
        var back = () => new SemesterWeeks([new ProposedWeek(1, start.AddDays(7)), new ProposedWeek(2, start)], start, start.AddDays(13));
        same.Should().Throw<ArgumentException>().WithMessage("weeks[1]:*must be after*");
        back.Should().Throw<ArgumentException>().WithMessage("weeks[1]:*must be after*");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(8)]
    public void SRS_CAL_06_an_iso_day_outside_1_to_7_is_a_programming_error(int isoDay)
    {
        var act = () => Semester().HolidayMask(isoDay, null, []);
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    private static readonly DateOnly Start = new(2026, 9, 28);
    private static readonly DateOnly End = new(2026, 12, 20);

    [Fact]
    public void SRS_CAL_02_valid_mondays_give_no_errors() =>
        SemesterWeeks.ValidateMondays([Start, Start.AddDays(7), Start.AddDays(14)], Start, End).Should().BeEmpty();

    [Fact]
    public void SRS_CAL_02_a_tuesday_is_reported_with_its_index() =>
        SemesterWeeks.ValidateMondays([Start, Start.AddDays(8)], Start, End).Should().ContainSingle().Which.Should().Be("mondays[1]: 2026-10-06 is not a Monday");

    [Fact]
    public void SRS_CAL_02_a_non_increasing_list_is_reported_with_its_index() =>
        SemesterWeeks.ValidateMondays([Start.AddDays(7), Start], Start, End).Should().ContainSingle().Which.Should().StartWith("mondays[1]: 2026-09-28 must be after");

    [Fact]
    public void SRS_CAL_02_a_week_entirely_outside_the_semester_is_reported()
    {
        SemesterWeeks.ValidateMondays([Start.AddDays(-14), Start], Start, End).Should().ContainSingle().Which.Should().StartWith("mondays[0]:");
        SemesterWeeks.ValidateMondays([Start, End.AddDays(8)], Start, End).Should().ContainSingle().Which.Should().StartWith("mondays[1]:");
    }

    [Fact]
    public void SRS_CAL_02_a_week_that_only_touches_the_semester_is_accepted()
    {
        SemesterWeeks.ValidateMondays([Start, Start.AddDays(7)], Start.AddDays(2), End).Should().BeEmpty();
    }

    [Fact]
    public void SRS_CAL_02_zero_or_64_mondays_give_one_count_error()
    {
        SemesterWeeks.ValidateMondays([], Start, End).Should().ContainSingle().Which.Should().StartWith("mondays:");
        var many = Enumerable.Range(0, 64).Select(i => Start.AddDays(i * 7)).ToArray();
        SemesterWeeks.ValidateMondays(many, Start, Start.AddDays(64 * 7)).Should().ContainSingle().Which.Should().StartWith("mondays:");
    }
}
