using Genesis.Scheduling.Calendar;

namespace Genesis.Scheduling.Tests.Calendar;

public sealed class SRS_CAL_02_WeekProposalTests
{
    private static DateOnly D(int year, int month, int day) => new(year, month, day);

    private static DateRange R(DateOnly first, DateOnly last) => new(first, last);

    private static DateOnly MondayOf(WeekProposalResult result, int week) => result.Weeks[week - 1].Monday;

    [Fact]
    public void SRS_CAL_02_semester_one_2026_27_has_14_weeks_with_the_vacation_skipped()
    {
        var result = WeekProposal.Propose(D(2026, 9, 28), D(2027, 1, 23), [R(D(2026, 12, 21), D(2027, 1, 10))]);

        result.Status.Should().Be(WeekProposalStatus.Ok);
        result.Weeks.Should().HaveCount(14);
        MondayOf(result, 1).Should().Be(D(2026, 9, 28));
        MondayOf(result, 7).Should().Be(D(2026, 11, 9));
        MondayOf(result, 12).Should().Be(D(2026, 12, 14));
        MondayOf(result, 13).Should().Be(D(2027, 1, 11));
        result.NoTeachingDays.Should().BeEmpty();
    }

    [Fact]
    public void SRS_CAL_02_semester_two_2027_skips_the_week_of_26_april_and_marks_3_and_4_may()
    {
        var result = WeekProposal.Propose(D(2027, 2, 22), D(2027, 6, 6), [R(D(2027, 4, 26), D(2027, 5, 4))]);

        result.Status.Should().Be(WeekProposalStatus.Ok);
        result.Weeks.Should().HaveCount(14);
        result.Weeks.Select(week => week.Monday).Should().NotContain(D(2027, 4, 26));
        MondayOf(result, 10).Should().Be(D(2027, 5, 3));
        result.NoTeachingDays.Should().Equal(D(2027, 5, 3), D(2027, 5, 4));
    }

    [Fact]
    public void SRS_CAL_02_e8_2027_28_semester_one_matches_the_screen_examples()
    {
        var result = WeekProposal.Propose(D(2027, 10, 4), D(2028, 1, 29), [R(D(2027, 12, 20), D(2028, 1, 9))]);

        result.Weeks.Should().HaveCount(14);
        MondayOf(result, 11).Should().Be(D(2027, 12, 13));
        MondayOf(result, 12).Should().Be(D(2028, 1, 10));
        MondayOf(result, 14).Should().Be(D(2028, 1, 24));
    }

    [Fact]
    public void SRS_CAL_02_e8_2027_28_semester_two_has_week_7_on_17_april_with_two_no_teaching_days()
    {
        var result = WeekProposal.Propose(D(2028, 2, 28), D(2028, 6, 11), [R(D(2028, 4, 10), D(2028, 4, 18))]);

        result.Weeks.Should().HaveCount(14);
        MondayOf(result, 7).Should().Be(D(2028, 4, 17));
        MondayOf(result, 14).Should().Be(D(2028, 6, 5));
        result.NoTeachingDays.Should().Equal(D(2028, 4, 17), D(2028, 4, 18));
    }

    [Fact]
    public void SRS_CAL_02_week_one_starts_on_the_monday_of_the_ISO_week_of_a_midweek_start()
    {
        var result = WeekProposal.Propose(D(2026, 9, 30), D(2026, 10, 14), []);

        result.Weeks.Select(week => week.Monday).Should().Equal(D(2026, 9, 28), D(2026, 10, 5), D(2026, 10, 12));
    }

    [Fact]
    public void SRS_CAL_02_a_saturday_start_begins_with_the_following_week()
    {
        var result = WeekProposal.Propose(D(2027, 10, 2), D(2027, 10, 22), []);

        result.Status.Should().Be(WeekProposalStatus.Ok);
        result.Weeks.Select(week => week.Monday).Should().Equal(D(2027, 10, 4), D(2027, 10, 11), D(2027, 10, 18));
        result.NoTeachingDays.Should().BeEmpty();
    }

    [Fact]
    public void SRS_CAL_02_a_sunday_start_keeps_week_one_odd_on_the_first_teaching_monday()
    {
        var result = WeekProposal.Propose(D(2028, 10, 1), D(2029, 1, 21), []);

        result.Status.Should().Be(WeekProposalStatus.Ok);
        MondayOf(result, 1).Should().Be(D(2028, 10, 2), because: "the week of 25 September has no weekday inside the semester");
        MondayOf(result, 2).Should().Be(D(2028, 10, 9));
        result.Weeks.Should().HaveCount(16);
    }

    [Fact]
    public void SRS_CAL_02_a_saturday_end_keeps_the_last_full_week_and_adds_none()
    {
        var result = WeekProposal.Propose(D(2026, 9, 28), D(2026, 10, 17), []);

        result.Weeks.Select(week => week.Monday).Should().Equal(D(2026, 9, 28), D(2026, 10, 5), D(2026, 10, 12));
    }

    [Fact]
    public void SRS_CAL_02_a_thursday_start_whose_thursday_and_friday_are_vacation_skips_that_week()
    {
        var result = WeekProposal.Propose(D(2026, 10, 1), D(2026, 10, 23), [R(D(2026, 10, 1), D(2026, 10, 2))]);

        result.Status.Should().Be(WeekProposalStatus.Ok);
        result.Weeks.Select(week => week.Monday).Should().Equal(D(2026, 10, 5), D(2026, 10, 12), D(2026, 10, 19));
        result.NoTeachingDays.Should().BeEmpty(because: "the vacation days fall in a skipped week");
    }

    [Fact]
    public void SRS_CAL_02_vacation_days_before_the_start_do_not_help_skip_a_partial_week()
    {
        var result = WeekProposal.Propose(D(2026, 10, 1), D(2026, 10, 9), [R(D(2026, 9, 28), D(2026, 10, 1))]);

        MondayOf(result, 1).Should().Be(D(2026, 9, 28), because: "Friday 2 October is a teaching day inside the semester");
        result.NoTeachingDays.Should().Equal(D(2026, 10, 1));
    }

    [Fact]
    public void SRS_CAL_02_a_weekend_only_semester_is_invalid_input()
    {
        WeekProposal.Propose(D(2026, 10, 3), D(2026, 10, 4), []).Status.Should().Be(WeekProposalStatus.InvalidInput);
    }

    [Fact]
    public void SRS_CAL_02_a_wednesday_to_sunday_vacation_inside_a_kept_week_yields_five_no_teaching_days_including_the_weekend()
    {
        var result = WeekProposal.Propose(D(2026, 9, 28), D(2026, 10, 18), [R(D(2026, 10, 7), D(2026, 10, 11))]);

        result.Weeks.Should().HaveCount(3);
        result.NoTeachingDays.Should().Equal(D(2026, 10, 7), D(2026, 10, 8), D(2026, 10, 9), D(2026, 10, 10), D(2026, 10, 11));
    }

    [Fact]
    public void SRS_CAL_02_vacation_days_outside_the_semester_are_never_no_teaching()
    {
        var result = WeekProposal.Propose(D(2026, 9, 30), D(2026, 10, 7), [R(D(2026, 9, 20), D(2026, 10, 1)), R(D(2026, 10, 7), D(2026, 10, 13))]);

        result.Status.Should().Be(WeekProposalStatus.Ok);
        result.NoTeachingDays.Should().Equal(D(2026, 9, 30), D(2026, 10, 1), D(2026, 10, 7));
    }

    [Fact]
    public void SRS_CAL_02_overlapping_and_unsorted_vacation_ranges_are_merged()
    {
        var result = WeekProposal.Propose(D(2026, 9, 28), D(2026, 10, 25), [R(D(2026, 10, 8), D(2026, 10, 13)), R(D(2026, 10, 5), D(2026, 10, 9))]);

        result.Weeks.Select(week => week.Monday).Should().Equal(D(2026, 9, 28), D(2026, 10, 12), D(2026, 10, 19));
        result.NoTeachingDays.Should().Equal(D(2026, 10, 12), D(2026, 10, 13));
    }

    [Fact]
    public void SRS_CAL_02_a_semester_that_is_entirely_vacation_is_invalid_input()
    {
        var result = WeekProposal.Propose(D(2026, 9, 28), D(2026, 10, 4), [R(D(2026, 9, 1), D(2026, 12, 31))]);

        result.Status.Should().Be(WeekProposalStatus.InvalidInput);
        result.Weeks.Should().BeEmpty();
    }
}
