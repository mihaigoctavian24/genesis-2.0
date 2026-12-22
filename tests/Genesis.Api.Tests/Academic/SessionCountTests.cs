using Genesis.Api.Modules.Academic.Domain;

namespace Genesis.Api.Tests.Academic;

/// <summary>SRS-ACA-06 (D-54): the session count of a component, in integers, from the weekly hours, the weeks and the session length.</summary>
public sealed class SessionCountTests
{
    [Theory]
    [InlineData(2, 14, 80, 14)]
    [InlineData(1, 14, 80, 7)]
    [InlineData(2, 7, 80, 7)]
    [InlineData(3, 14, 80, 21)]
    [InlineData(4, 14, 80, 28)]
    [InlineData(1, 7, 80, 4)]
    [InlineData(1, 14, 100, 6)]
    [InlineData(2, 14, 120, 9)]
    [InlineData(1, 1, 80, 1)]
    [InlineData(1, 1, 60, 1)]
    [InlineData(1, 1, 5, 8)]
    public void TheCountIsTheNominalMinutesOverTheSessionLengthRoundedHalfUp(int hours, int weeks, int minutes, int expected)
    {
        var result = SessionCount.Compute(hours, weeks, minutes);

        result.Reason.Should().BeNull();
        result.Sessions.Should().Be(expected);
    }

    [Theory]
    [InlineData(1, 7, 80)]
    [InlineData(1, 14, 80)]
    [InlineData(7, 14, 40)]
    public void TheCountEqualsTheExactRoundingHalfUpOfTheRealQuotient(int hours, int weeks, int minutes)
    {
        var exact = hours * weeks * SessionCount.NominalHourMinutes / (decimal)minutes;

        SessionCount.Compute(hours, weeks, minutes).Sessions.Should().Be((int)decimal.Floor(exact + 0.5m));
    }

    [Fact]
    public void On14WeeksAnd80MinutesEveryWeeklyHourIs7Sessions()
    {
        for (var hours = 1; hours <= 18; hours++)
        {
            SessionCount.Compute(hours, 14, 80).Sessions.Should().Be(7 * hours);
        }
    }

    [Fact]
    public void ANominalHourIs40MinutesAndNot60()
    {
        SessionCount.NominalHourMinutes.Should().Be(40);
        SessionCount.Compute(3, 14, 60).Sessions.Should().Be(28, because: "3·14·40/60 = 28, while a 60-minute hour would give 42");
    }

    [Fact]
    public void NoWeeklyHoursMeansThereIsNothingToTeach()
    {
        var result = SessionCount.Compute(0, 14, 80);

        result.Sessions.Should().BeNull();
        result.Reason.Should().Be(SessionCountReasons.NoHours);
    }

    [Theory]
    [InlineData(19, 14, 80)]
    [InlineData(40, 14, 80)]
    [InlineData(1, 1, 720)]
    public void ACountBelow1OrAbove126IsOutOfRange(int hours, int weeks, int minutes)
    {
        var result = SessionCount.Compute(hours, weeks, minutes);

        result.Sessions.Should().BeNull();
        result.Reason.Should().Be(SessionCountReasons.OutOfRange);
    }

    [Fact]
    public void TheLargestCountIs126Sessions()
    {
        SessionCount.Compute(18, 14, 80).Sessions.Should().Be(126);
        SessionCount.Compute(1, 63, 20).Sessions.Should().Be(126);
        SessionCount.Compute(1, 63, 19).Reason.Should().Be(SessionCountReasons.OutOfRange);
    }

    [Theory]
    [InlineData(-1, 14, 80)]
    [InlineData(2, 0, 80)]
    [InlineData(2, 64, 80)]
    [InlineData(2, 14, 0)]
    [InlineData(2, 14, -5)]
    public void InputsThatAreNotPositiveNumbersInRangeAreInvalid(int hours, int weeks, int minutes) =>
        SessionCount.Compute(hours, weeks, minutes).Reason.Should().Be(SessionCountReasons.InvalidInput);

    [Theory]
    [InlineData("lecture", "amphitheatre,lecture_room")]
    [InlineData("seminar", "seminar,lecture_room")]
    [InlineData("lab", "lab,computer_lab")]
    [InlineData("project", "seminar")]
    public void TheDefaultRoomTypesFollowTheActivity(string activity, string expected) =>
        DefaultRoomTypes.For(activity).Should().Equal(expected.Split(','));
}
