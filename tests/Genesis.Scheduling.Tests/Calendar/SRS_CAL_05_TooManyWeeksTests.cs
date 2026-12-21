using System.Diagnostics;
using Genesis.Scheduling.Calendar;

namespace Genesis.Scheduling.Tests.Calendar;

public sealed class SRS_CAL_05_TooManyWeeksTests
{
    private static readonly DateOnly Monday = new(2026, 9, 28);

    [Fact]
    public void SRS_CAL_05_63_kept_weeks_are_accepted()
    {
        var result = WeekProposal.Propose(Monday, Monday.AddDays((63 * 7) - 1), []);

        result.Status.Should().Be(WeekProposalStatus.Ok);
        result.Weeks.Should().HaveCount(63);
    }

    [Fact]
    public void SRS_CAL_05_64_kept_weeks_are_too_many()
    {
        var result = WeekProposal.Propose(Monday, Monday.AddDays((64 * 7) - 1), []);

        result.Status.Should().Be(WeekProposalStatus.TooManyWeeks);
        result.Weeks.Should().BeEmpty();
    }

    [Fact]
    public void SRS_CAL_05_vacation_weeks_do_not_count_toward_the_limit()
    {
        var result = WeekProposal.Propose(Monday, Monday.AddDays((66 * 7) - 1), [new DateRange(Monday.AddDays(7), Monday.AddDays((4 * 7) - 1))]);

        result.Status.Should().Be(WeekProposalStatus.Ok);
        result.Weeks.Should().HaveCount(63);
    }

    [Fact]
    public void SRS_CAL_05_the_widest_possible_span_is_refused_by_arithmetic_without_a_loop()
    {
        var stopwatch = Stopwatch.StartNew();
        var result = WeekProposal.Propose(DateOnly.MinValue, DateOnly.MaxValue, []);
        stopwatch.Stop();

        result.Status.Should().Be(WeekProposalStatus.TooManyWeeks);
        stopwatch.ElapsedMilliseconds.Should().BeLessThan(100);
    }

    [Fact]
    public void SRS_CAL_05_a_span_just_over_the_day_limit_is_too_many_weeks()
    {
        var result = WeekProposal.Propose(Monday, Monday.AddDays(WeekProposal.MaxSpanDays), []);

        result.Status.Should().Be(WeekProposalStatus.TooManyWeeks);
    }

    [Fact]
    public void SRS_CAL_05_a_long_span_covered_by_vacations_is_bounded_work()
    {
        var stopwatch = Stopwatch.StartNew();
        var result = WeekProposal.Propose(Monday, Monday.AddDays(WeekProposal.MaxSpanDays - 1), [new DateRange(Monday, Monday.AddDays(WeekProposal.MaxSpanDays - 1))]);
        stopwatch.Stop();

        result.Status.Should().Be(WeekProposalStatus.InvalidInput);
        stopwatch.ElapsedMilliseconds.Should().BeLessThan(100);
    }

    [Fact]
    public void SRS_CAL_05_65_vacation_ranges_are_invalid_input()
    {
        var ranges = Enumerable.Range(0, 65).Select(i => new DateRange(Monday.AddDays(i * 2), Monday.AddDays(i * 2))).ToArray();

        WeekProposal.Propose(Monday, Monday.AddDays(200), ranges).Status.Should().Be(WeekProposalStatus.InvalidInput);
    }

    [Fact]
    public void SRS_CAL_05_64_vacation_ranges_are_accepted()
    {
        var ranges = Enumerable.Range(0, WeekProposal.MaxVacationRanges).Select(i => new DateRange(Monday.AddDays(i * 2), Monday.AddDays(i * 2))).ToArray();

        WeekProposal.Propose(Monday, Monday.AddDays(200), ranges).Status.Should().Be(WeekProposalStatus.Ok);
    }

    [Fact]
    public void SRS_CAL_05_an_end_before_the_start_is_invalid_input()
    {
        var result = WeekProposal.Propose(Monday, Monday.AddDays(-1), []);

        result.Status.Should().Be(WeekProposalStatus.InvalidInput);
        result.Message.Should().NotBeNullOrEmpty();
    }
}
