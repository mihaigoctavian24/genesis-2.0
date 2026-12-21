using System.Text.Json;
using Genesis.Api.Modules.Rules.Domain;

namespace Genesis.Api.Tests.Rules;

public sealed class RuleParameterValidatorsTests
{
    private static IReadOnlyList<RuleParamIssue> Check(string type, string json)
    {
        using var document = JsonDocument.Parse(json);
        return RuleParameterValidators.Validate(RuleTypeCatalog.Find(type)!, document.RootElement.Clone());
    }

    [Theory]
    [InlineData("max_hours_per_day", """{"hours":6}""")]
    [InlineData("max_days", """{"days":3}""")]
    [InlineData("day_off", """{"day":5}""")]
    [InlineData("not_before", """{"time":"10:00"}""")]
    [InlineData("building_only", """{"building_id":"6f9619ff-8b86-d011-b42d-00c04fc964ff"}""")]
    [InlineData("fixed_day", """{"days":[2,4]}""")]
    [InlineData("time_window", """{"from":"08:30","to":"14:50"}""")]
    [InlineData("time_window", """{"from":"08:30","to":"14:50","days":[1,2]}""")]
    [InlineData("room_pin", """{"room_id":"6f9619ff-8b86-d011-b42d-00c04fc964ff"}""")]
    [InlineData("same_day_as", """{"section_id":"6f9619ff-8b86-d011-b42d-00c04fc964ff"}""")]
    [InlineData("after", """{"section_id":"6f9619ff-8b86-d011-b42d-00c04fc964ff"}""")]
    [InlineData("alternate_with", """{"section_id":"6f9619ff-8b86-d011-b42d-00c04fc964ff"}""")]
    [InlineData("free_day", """{"day":3}""")]
    [InlineData("no_gaps_over", """{"minutes":120}""")]
    [InlineData("preferred_buildings", """{"building_ids":["6f9619ff-8b86-d011-b42d-00c04fc964ff"]}""")]
    [InlineData("blocked_window", """{"day":4,"from":"08:00","to":"12:50"}""")]
    [InlineData("avoid_window", """{"day":5,"from":"13:00","to":"14:50"}""")]
    [InlineData("online_weeks", """{"weeks_mask":3584,"room_id":"6f9619ff-8b86-d011-b42d-00c04fc964ff"}""")]
    public void TheExampleOfEveryTypeIsValid(string type, string json)
    {
        Check(type, json).Should().BeEmpty();
    }

    [Fact]
    public void ZeroHoursIsRefusedAtTheHoursPath()
    {
        var issues = Check("max_hours_per_day", """{"hours":0}""");

        issues.Should().ContainSingle().Which.Should().Match<RuleParamIssue>(i => i.Path == "params.hours" && i.Code == "rules.params.invalid");
    }

    [Fact]
    public void ATimeWindowThatEndsBeforeItStartsIsRefused()
    {
        var issues = Check("time_window", """{"from":"16:00","to":"08:00"}""");

        issues.Should().ContainSingle().Which.Path.Should().Be("params.to");
    }

    [Fact]
    public void ATimeWindowOfZeroLengthIsRefused()
    {
        Check("time_window", """{"from":"10:00","to":"10:00"}""").Should().ContainSingle();
    }

    [Theory]
    [InlineData("""{"day":8}""")]
    [InlineData("""{"day":0}""")]
    [InlineData("""{"day":"1"}""")]
    [InlineData("""{"day":1.5}""")]
    public void ADayOutsideOneToSevenIsRefused(string json)
    {
        Check("day_off", json).Should().ContainSingle().Which.Path.Should().Be("params.day");
    }

    [Fact]
    public void AnUnknownMemberIsRefusedWithItsOwnCode()
    {
        var issues = Check("day_off", """{"day":1,"extra":true}""");

        issues.Should().ContainSingle().Which.Should().Match<RuleParamIssue>(i => i.Path == "params.extra" && i.Code == "rules.params.unknown_member");
    }

    [Theory]
    [InlineData("""{"time":"10:03"}""")]
    [InlineData("""{"time":"9:00"}""")]
    [InlineData("""{"time":"24:00"}""")]
    [InlineData("""{"time":"10:60"}""")]
    [InlineData("""{"time":1000}""")]
    public void ATimeThatIsNotAnAlignedHourAndMinuteIsRefused(string json)
    {
        Check("not_before", json).Should().ContainSingle().Which.Path.Should().Be("params.time");
    }

    [Fact]
    public void ARequiredParameterThatIsMissingIsRefused()
    {
        Check("blocked_window", """{"day":4,"from":"08:00"}""").Should().ContainSingle().Which.Path.Should().Be("params.to");
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("\"x\"")]
    [InlineData("3")]
    [InlineData("null")]
    public void ParametersThatAreNotAnObjectAreRefused(string json)
    {
        Check("day_off", json).Should().ContainSingle().Which.Path.Should().Be("params");
    }

    [Theory]
    [InlineData("""{"days":[]}""")]
    [InlineData("""{"days":[1,1]}""")]
    [InlineData("""{"days":[1,9]}""")]
    [InlineData("""{"days":3}""")]
    public void AListOfDaysThatIsEmptyRepeatedOrOutOfRangeIsRefused(string json)
    {
        Check("fixed_day", json).Should().ContainSingle().Which.Path.Should().Be("params.days");
    }

    [Fact]
    public void ANestedValueWhereAScalarIsExpectedIsRefusedWithoutDescending()
    {
        Check("day_off", """{"day":{"a":{"b":{"c":1}}}}""").Should().ContainSingle().Which.Path.Should().Be("params.day");
    }

    [Fact]
    public void ADuplicateMemberIsRefused()
    {
        Check("day_off", """{"day":1,"day":2}""").Should().ContainSingle().Which.Path.Should().Be("params.day");
    }

    [Theory]
    [InlineData("""{"building_ids":["not-a-guid"]}""")]
    [InlineData("""{"building_ids":[]}""")]
    [InlineData("""{"building_ids":["6f9619ff-8b86-d011-b42d-00c04fc964ff","6F9619FF-8B86-D011-B42D-00C04FC964FF"]}""")]
    public void AListOfBuildingsNeedsDistinctIdentifiers(string json)
    {
        Check("preferred_buildings", json).Should().ContainSingle().Which.Path.Should().Be("params.building_ids");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void AWeekMaskMustBePositive(long mask)
    {
        Check("online_weeks", $$"""{"weeks_mask":{{mask}},"room_id":"6f9619ff-8b86-d011-b42d-00c04fc964ff"}""")
            .Should().ContainSingle().Which.Path.Should().Be("params.weeks_mask");
    }

    [Fact]
    public void GapMinutesMustBeAMultipleOfFive()
    {
        Check("no_gaps_over", """{"minutes":7}""").Should().ContainSingle().Which.Path.Should().Be("params.minutes");
    }

    [Theory]
    [InlineData("blocked_window", "soft", true)]
    [InlineData("blocked_window", "hard", false)]
    [InlineData("avoid_window", "hard", true)]
    [InlineData("avoid_window", "soft", false)]
    [InlineData("online_weeks", "soft", true)]
    [InlineData("max_days", "soft", false)]
    [InlineData("max_days", "hard", false)]
    public void ATypeThatFixesItsStrengthRefusesTheOther(string type, string strength, bool refused)
    {
        var issue = RuleParameterValidators.CheckStrength(RuleTypeCatalog.Find(type)!, strength);

        (issue is not null).Should().Be(refused);
        if (refused)
        {
            issue!.Code.Should().Be("rules.strength.fixed");
            issue.Path.Should().Be("strength");
        }
    }
}
