using Genesis.Api.Modules.Academic.Domain;

namespace Genesis.Api.Tests.Academic;

/// <summary>SRS-ACA-03 and SRS-ACA-04: the pure rules of the student-group tree and of a course's weekly hours.</summary>
public sealed class GroupTreeRulesTests
{
    private static readonly Guid Year = Guid.CreateVersion7();
    private static readonly Guid Series = Guid.CreateVersion7();
    private static readonly Guid GroupA = Guid.CreateVersion7();
    private static readonly Guid GroupB = Guid.CreateVersion7();
    private static readonly Guid SubA1 = Guid.CreateVersion7();
    private static readonly Guid SubA2 = Guid.CreateVersion7();

    [Theory]
    [InlineData("year", "series", true)]
    [InlineData("series", "group", true)]
    [InlineData("group", "subgroup", true)]
    [InlineData("year", "group", false)]
    [InlineData("year", "subgroup", false)]
    [InlineData("series", "subgroup", false)]
    [InlineData("series", "series", false)]
    [InlineData("group", "series", false)]
    [InlineData("subgroup", "group", false)]
    [InlineData("subgroup", "subgroup", false)]
    [InlineData("class", "group", false)]
    [InlineData("year", "Series", false)]
    public void ARulesChildHasTheLevelImmediatelyBelowItsParent(string parent, string child, bool valid) =>
        GroupTreeRules.IsValidChild(parent, child).Should().Be(valid);

    [Fact]
    public void ASubgroupHasNoChildLevelAndAnUnknownLevelHasNone()
    {
        GroupTreeRules.ChildKind("subgroup").Should().BeNull();
        GroupTreeRules.ChildKind("class").Should().BeNull();
        GroupTreeRules.ChildKind("year").Should().Be("series");
    }

    [Fact]
    public void AnInnerNodeCountsTheSumOfItsLeavesAndALeafItsOwnSize()
    {
        var sizes = GroupTreeRules.EffectiveSizes(
        [
            new(Year, null, "year", null),
            new(Series, Year, "series", null),
            new(GroupA, Series, "group", 28),
            new(GroupB, Series, "group", 27),
        ]);

        sizes.Effective[GroupA].Should().Be(28);
        sizes.Effective[Series].Should().Be(55);
        sizes.Effective[Year].Should().Be(55);
        sizes.LeavesWithoutSize.Should().BeEmpty();
    }

    [Fact]
    public void AStoredSizeOnAnInnerNodeOverridesTheSumAndTheOverrideFlowsUp()
    {
        var sizes = GroupTreeRules.EffectiveSizes(
        [
            new(Year, null, "year", null),
            new(Series, Year, "series", 60),
            new(GroupA, Series, "group", 28),
            new(GroupB, Series, "group", 27),
        ]);

        sizes.Effective[Series].Should().Be(60);
        sizes.Effective[Year].Should().Be(60);
    }

    [Fact]
    public void ASubgroupSumReplacesNothingBelowItButCountsIntoItsGroup()
    {
        var sizes = GroupTreeRules.EffectiveSizes(
        [
            new(GroupA, null, "group", null),
            new(SubA1, GroupA, "subgroup", 14),
            new(SubA2, GroupA, "subgroup", 13),
        ]);

        sizes.Effective[GroupA].Should().Be(27);
    }

    [Fact]
    public void ALeafWithoutASizeIsListedAndCountsZero()
    {
        var sizes = GroupTreeRules.EffectiveSizes(
        [
            new(Series, null, "series", null),
            new(GroupA, Series, "group", 20),
            new(GroupB, Series, "group", null),
        ]);

        sizes.LeavesWithoutSize.Should().Equal(GroupB);
        sizes.Effective[GroupB].Should().Be(0);
        sizes.Effective[Series].Should().Be(20);
    }

    [Fact]
    public void ACycleInTheDataCountsAsNoChildrenInsteadOfLoopingForever()
    {
        var sizes = GroupTreeRules.EffectiveSizes(
        [
            new(GroupA, GroupB, "group", 5),
            new(GroupB, GroupA, "group", 7),
        ]);

        sizes.Effective.Should().ContainKeys(GroupA, GroupB);
    }

    [Fact]
    public void AParentOutsideTheListMakesTheNodeARoot()
    {
        var sizes = GroupTreeRules.EffectiveSizes([new(GroupA, Guid.CreateVersion7(), "group", 12)]);

        sizes.Effective[GroupA].Should().Be(12);
    }

    [Fact]
    public void WholeHoursOfTheFourActivityTypesAreValidAndStoredInAFixedOrder()
    {
        var (hours, error) = NominalHours.Validate(new Dictionary<string, decimal> { ["seminar"] = 1, ["lecture"] = 2, ["lab"] = 0, ["project"] = 40 });

        error.Should().BeNull();
        hours.Should().BeEquivalentTo(new Dictionary<string, int> { ["lab"] = 0, ["lecture"] = 2, ["project"] = 40, ["seminar"] = 1 });
        NominalHours.ToJson(hours!).Should().Be("""{"lab":0,"lecture":2,"project":40,"seminar":1}""");
    }

    [Fact]
    public void NoHoursAtAllIsAnEmptyObjectButAnAbsentValueIsRefused()
    {
        NominalHours.Validate(new Dictionary<string, decimal>()).Error.Should().BeNull();
        NominalHours.Validate(null).Error.Should().NotBeNull();
    }

    [Theory]
    [InlineData("lecture", -1)]
    [InlineData("lecture", 2.5)]
    [InlineData("seminar", 41)]
    [InlineData("exam", 1)]
    [InlineData("Lecture", 1)]
    public void ANegativeFractionalOrTooLargeValueOrAnUnknownKeyIsRefused(string key, decimal value) =>
        NominalHours.Validate(new Dictionary<string, decimal> { [key] = value }).Error.Should().NotBeNull();

    [Fact]
    public void AnUnknownKeyIsNamedWithoutControlCharacters()
    {
        var (_, error) = NominalHours.Validate(new Dictionary<string, decimal> { ["bad\nkey"] = 1 });

        error.Should().NotContain("\n");
    }

    [Fact]
    public void StoredHoursReadBackAsAWholeNumberDictionary() =>
        NominalHours.FromJson("""{"lecture":2,"seminar":1}""").Should().Equal(new Dictionary<string, int> { ["lecture"] = 2, ["seminar"] = 1 });
}
