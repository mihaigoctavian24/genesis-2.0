using Genesis.Api.Modules.Rules.Domain;

namespace Genesis.Api.Tests.Rules;

public sealed class RuleTypeCatalogTests
{
    private static readonly string[] Keys =
    [
        "max_hours_per_day", "max_days", "day_off", "not_before", "building_only", "fixed_day", "time_window", "room_pin",
        "same_day_as", "after", "alternate_with", "free_day", "no_gaps_over", "preferred_buildings", "blocked_window",
        "avoid_window", "online_weeks",
    ];

    [Fact]
    public void TheCatalogHoldsTheSeventeenTypesOfTheSpecification()
    {
        RuleTypeCatalog.All.Should().HaveCount(17);
        RuleTypeCatalog.All.Select(t => t.Key).Should().BeEquivalentTo(Keys);
    }

    [Fact]
    public void EveryTypeHasTargetsParametersAndMatchesTheStoredKeyShape()
    {
        foreach (var type in RuleTypeCatalog.All)
        {
            type.Key.Should().MatchRegex("^[a-z][a-z_]*$");
            type.Targets.Should().NotBeEmpty();
            type.Targets.Should().OnlyContain(t => RuleTargetKinds.All.Contains(t));
            type.Fields.Should().NotBeEmpty();
            type.Fields.Select(f => f.Name).Should().OnlyHaveUniqueItems();
        }
    }

    [Theory]
    [InlineData("blocked_window", "hard")]
    [InlineData("online_weeks", "hard")]
    [InlineData("avoid_window", "soft")]
    public void BlockedWindowAndOnlineWeeksAreAlwaysHardAndAvoidWindowAlwaysSoft(string key, string strength)
    {
        RuleTypeCatalog.Find(key)!.FixedStrength.Should().Be(strength);
    }

    [Fact]
    public void OnlyThoseThreeTypesFixTheirStrength()
    {
        RuleTypeCatalog.All.Where(t => t.FixedStrength is not null).Select(t => t.Key)
            .Should().BeEquivalentTo("blocked_window", "online_weeks", "avoid_window");
    }

    [Fact]
    public void FixedDayAcceptsTheTeacherTarget()
    {
        RuleTypeCatalog.Find("fixed_day")!.Targets.Should().Contain("teacher").And.Contain("component").And.Contain("section");
    }

    [Fact]
    public void AlternateWithIsOnlyForSections()
    {
        RuleTypeCatalog.Find("alternate_with")!.Targets.Should().Equal("section");
    }

    [Fact]
    public void AnUnknownTypeIsNotInTheCatalog()
    {
        RuleTypeCatalog.Find("mystery").Should().BeNull();
        RuleTypeCatalog.Find(null).Should().BeNull();
    }

    [Fact]
    public void TheSchemaOfTimeWindowRequiresFromAndToWithTheTimePattern()
    {
        var schema = RuleParameterSchema.For(RuleTypeCatalog.Find("time_window")!);

        schema.GetProperty("required").EnumerateArray().Select(e => e.GetString()).Should().BeEquivalentTo("from", "to");
        schema.GetProperty("additionalProperties").GetBoolean().Should().BeFalse();
        schema.GetProperty("properties").GetProperty("from").GetProperty("pattern").GetString().Should().Be(RuleParameterSchema.TimePattern);
        schema.GetProperty("properties").GetProperty("days").GetProperty("type").GetString().Should().Be("array");
    }

    [Fact]
    public void EveryTypeHasASchemaThatListsExactlyItsFields()
    {
        foreach (var type in RuleTypeCatalog.All)
        {
            var schema = RuleParameterSchema.For(type);
            schema.GetProperty("type").GetString().Should().Be("object");
            schema.GetProperty("properties").EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo(type.Fields.Select(f => f.Name));
            schema.GetProperty("required").EnumerateArray().Select(e => e.GetString()).Should().BeEquivalentTo(type.Fields.Where(f => f.Required).Select(f => f.Name));
        }
    }

    [Fact]
    public void ADayFieldSchemaBoundsTheDaysToOneThroughSeven()
    {
        var day = RuleParameterSchema.For(RuleTypeCatalog.Find("day_off")!).GetProperty("properties").GetProperty("day");

        day.GetProperty("minimum").GetInt32().Should().Be(1);
        day.GetProperty("maximum").GetInt32().Should().Be(7);
    }

    [Fact]
    public void TheTypedFormOfAnUnreadableDocumentHasNoCombinationRule()
    {
        var type = RuleTypeCatalog.Find("max_hours_per_day")!;

        RuleTypeCatalog.ToScheduling(type, "{\"hours\":0}").Should().BeOfType<Genesis.Scheduling.Rules.RuleParameters.Other>();
        RuleTypeCatalog.ToScheduling(type, "not json").Should().BeOfType<Genesis.Scheduling.Rules.RuleParameters.Other>();
        RuleTypeCatalog.ToScheduling(type, "{\"hours\":6}").Should().Be(new Genesis.Scheduling.Rules.RuleParameters.MaxHoursPerDay(6));
    }

    [Fact]
    public void TheCombinationReadsTheFixedDaysOfAValidDocument()
    {
        var type = RuleTypeCatalog.Find("fixed_day")!;

        var parameters = (Genesis.Scheduling.Rules.RuleParameters.FixedDays)RuleTypeCatalog.ToScheduling(type, "{\"days\":[4,2]}");

        parameters.Days.Should().Equal(2, 4);
    }
}
