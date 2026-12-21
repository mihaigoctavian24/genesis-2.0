using System.Text.Json;
using Genesis.Api.Modules.Rules.Domain;
using Genesis.Scheduling.Time;

namespace Genesis.Api.Tests.Rules;

public sealed class RuleImpactTests
{
    // Monday to Friday, 08:00 to 20:00, with four starts a day.
    private static readonly TimeGrid Grid = TimeGrid.Create(
        5,
        Enumerable.Range(1, 5).ToDictionary(d => d, _ => new DayWindow(new TimeOnly(8, 0), new TimeOnly(20, 0))),
        [new TimeOnly(8, 0), new TimeOnly(9, 40), new TimeOnly(11, 20), new TimeOnly(13, 0)]).Grid!;

    private static double? Estimate(string type, string json, TimeGrid? grid = null)
    {
        using var document = JsonDocument.Parse(json);
        return RuleImpact.Estimate(RuleTypeCatalog.Find(type)!, document.RootElement.Clone(), grid ?? Grid);
    }

    [Fact]
    public void NotBeforeTenRemovesTheTwoEarlyStartsOfFour()
    {
        Estimate("not_before", """{"time":"10:00"}""").Should().Be(0.5);
    }

    [Fact]
    public void ADayOffRemovesOneDayOfFive()
    {
        Estimate("day_off", """{"day":5}""").Should().Be(0.2);
    }

    [Fact]
    public void ADayThatTheGridDoesNotTeachRemovesNothing()
    {
        Estimate("day_off", """{"day":7}""").Should().Be(0);
    }

    [Fact]
    public void ABlockedWindowRemovesTheStartsInsideItOnItsDay()
    {
        // Wednesday 08:00 to 12:50 holds the starts 08:00, 09:40 and 11:20: three of the twenty.
        Estimate("blocked_window", """{"day":3,"from":"08:00","to":"12:50"}""").Should().Be(0.15);
    }

    [Fact]
    public void AnAvoidWindowIsEstimatedLikeABlockedOne()
    {
        Estimate("avoid_window", """{"day":3,"from":"08:00","to":"12:50"}""").Should().Be(0.15);
    }

    [Fact]
    public void ATimeWindowRemovesTheStartsOutsideIt()
    {
        // From 10:00 to 14:00 keeps 11:20 and 13:00: half of the starts go.
        Estimate("time_window", """{"from":"10:00","to":"14:00"}""").Should().Be(0.5);
    }

    [Fact]
    public void ATimeWindowOnTwoDaysOnlyJudgesThoseDays()
    {
        // The window keeps 11:20 and 13:00 on Monday and Tuesday: 4 of the 20 starts go.
        Estimate("time_window", """{"from":"10:00","to":"14:00","days":[1,2]}""").Should().Be(0.2);
    }

    [Fact]
    public void FixedDaysRemoveTheOtherDays()
    {
        Estimate("fixed_day", """{"days":[2,4]}""").Should().Be(0.6);
    }

    [Theory]
    [InlineData("max_hours_per_day", """{"hours":6}""")]
    [InlineData("max_days", """{"days":3}""")]
    [InlineData("no_gaps_over", """{"minutes":120}""")]
    [InlineData("room_pin", """{"room_id":"6f9619ff-8b86-d011-b42d-00c04fc964ff"}""")]
    [InlineData("alternate_with", """{"section_id":"6f9619ff-8b86-d011-b42d-00c04fc964ff"}""")]
    public void ARuleThatDoesNotRestrictTimeHasNoImpact(string type, string json)
    {
        Estimate(type, json).Should().BeNull();
    }

    [Fact]
    public void AGridWithoutDeclaredStartsCountsEveryAlignedMinuteOfTheWindow()
    {
        var open = TimeGrid.Create(15, new Dictionary<int, DayWindow> { [1] = new(new TimeOnly(8, 0), new TimeOnly(12, 0)) }, []).Grid!;

        // 16 aligned starts; not before 10:00 removes the eight of 08:00 to 09:45.
        Estimate("not_before", """{"time":"10:00"}""", open).Should().Be(0.5);
    }
}
