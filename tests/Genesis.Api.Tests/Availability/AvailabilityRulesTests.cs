using Genesis.Api.Modules.Availability.Domain;
using Genesis.Contracts.Availability;
using Genesis.Scheduling.Model;

namespace Genesis.Api.Tests.Availability;

public sealed class AvailabilityRulesTests
{
    // Monday to Friday, 08:30 to 19:20, as the model grid of the bachelor programmes.
    private static readonly InstitutionalWindow Window = InstitutionalWindow.Union(
        ["""{"1": ["08:30","19:20"], "2": ["08:30","19:20"], "3": ["08:30","19:20"], "4": ["08:30","19:20"], "5": ["08:30","19:20"]}"""]);

    private static readonly WeekMask Weeks = WeekMask.FromWeeks(Enumerable.Range(1, 14));

    private static AvailabilityIntervalDto Interval(int day = 1, string start = "10:00", string end = "12:00", string kind = "unavailable", long? mask = null) =>
        new(day, start, end, kind, mask);

    private static AvailabilityCheck Check(params AvailabilityIntervalDto[] intervals) => AvailabilityRules.Check(intervals, Window, Weeks);

    [Fact]
    public void AValidAvailabilityIsReturnedOrderedByDayAndStart()
    {
        var check = Check(Interval(day: 3, start: "14:00", end: "16:00"), Interval(day: 1, start: "10:00", end: "12:00"), Interval(day: 1, start: "08:30", end: "09:30", kind: "preferred"));

        check.IsValid.Should().BeTrue();
        check.Intervals.Select(i => (i.Day, i.Start.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture))).Should().Equal((1, "08:30"), (1, "10:00"), (3, "14:00"));
    }

    [Fact]
    public void AnEmptyAvailabilityIsValid()
    {
        Check().IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData(1, "08:00", "09:00")]
    [InlineData(1, "19:00", "19:30")]
    [InlineData(6, "10:00", "12:00")]
    public void AnIntervalOutsideTheInstitutionalWindowIsRefused(int day, string start, string end)
    {
        var check = Check(Interval(day: day, start: start, end: end));

        check.Errors.Keys.Should().Equal("intervals[0]");
    }

    [Theory]
    [InlineData("10:03", "12:00", "intervals[0].start")]
    [InlineData("10:00", "12:07", "intervals[0].end")]
    [InlineData("10:00", "10:00", "intervals[0].end")]
    [InlineData("12:00", "10:00", "intervals[0].end")]
    [InlineData("ten", "12:00", "intervals[0].start")]
    public void ATimeOffTheFiveMinuteGridOrAnEmptyIntervalIsRefused(string start, string end, string field)
    {
        var check = Check(Interval(start: start, end: end));

        check.Errors.Keys.Should().Contain(field);
    }

    [Fact]
    public void TwoIntervalsOfTheSameKindThatOverlapInTimeAndWeeksAreRefused()
    {
        var check = Check(Interval(start: "10:00", end: "12:00"), Interval(start: "11:00", end: "13:00"));

        check.Errors.Keys.Should().Equal("intervals[1]");
    }

    [Fact]
    public void IntervalsOfDifferentKindsMayOverlap()
    {
        Check(Interval(kind: "unavailable"), Interval(kind: "preferred")).IsValid.Should().BeTrue();
    }

    [Fact]
    public void IntervalsThatTouchOrKeepToOtherWeeksDoNotOverlap()
    {
        var oddWeeks = WeekMask.FromWeeks([1, 3, 5, 7, 9, 11, 13]).ToInt64();
        var evenWeeks = WeekMask.FromWeeks([2, 4, 6, 8, 10, 12, 14]).ToInt64();

        Check(Interval(start: "10:00", end: "12:00"), Interval(start: "12:00", end: "14:00")).IsValid.Should().BeTrue();
        Check(Interval(mask: oddWeeks), Interval(mask: evenWeeks)).IsValid.Should().BeTrue();
        Check(Interval(mask: oddWeeks), Interval()).IsValid.Should().BeFalse();
    }

    [Theory]
    [InlineData(1L << 14)]
    [InlineData(0L)]
    [InlineData(-1L)]
    public void AWeekMaskWithAWeekOutsideTheSemesterOrNoWeekIsRefused(long mask)
    {
        var check = Check(Interval(mask: mask));

        check.Errors.Keys.Should().Equal("intervals[0].weekMask");
    }

    [Theory]
    [InlineData(0, "unavailable")]
    [InlineData(8, "unavailable")]
    [InlineData(1, "wish")]
    public void ADayOrAKindThatIsNotOneOfTheChoicesIsRefused(int day, string kind)
    {
        Check(Interval(day: day, kind: kind)).IsValid.Should().BeFalse();
    }

    [Fact]
    public void MoreThanTheLimitOfIntervalsIsRefused()
    {
        var many = Enumerable.Range(0, AvailabilityRules.MaxIntervals + 1).Select(_ => Interval()).ToArray();

        Check(many).Errors.Keys.Should().Equal("intervals");
    }

    [Fact]
    public void AMissingListIsRefused()
    {
        AvailabilityRules.Check(null, Window, Weeks).Errors.Keys.Should().Equal("intervals");
    }

    [Fact]
    public void TheWindowOfSeveralGridsHoldsTheEarliestStartAndTheLatestEndOfEachDay()
    {
        var window = InstitutionalWindow.Union(
            ["""{"1": ["08:30","19:20"]}""", """{"1": ["16:30","20:50"], "6": ["09:00","17:50"]}""", "not json", """{"9": ["08:00","09:00"]}"""]);

        window.Days.Keys.Should().BeEquivalentTo([1, 6]);
        window.Days[1].Should().Be((new TimeOnly(8, 30), new TimeOnly(20, 50)));
    }
}
