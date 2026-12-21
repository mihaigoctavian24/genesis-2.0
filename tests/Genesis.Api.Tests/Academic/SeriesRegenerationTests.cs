using Genesis.Api.Modules.Academic.Application;
using Genesis.Scheduling.Model;

namespace Genesis.Api.Tests.Academic;

/// <summary>SRS-ACA-10 (D-21): the series of a section are matched to a new derivation by ordinal.</summary>
public sealed class SeriesRegenerationTests
{
    private static readonly IReadOnlySet<int> NothingPlaced = new HashSet<int>();

    private static ExistingSeries Stored(int ordinal, string pattern = "weekly", string parity = "free", WeekMask? mask = null, int minutes = 80, bool retired = false) =>
        new(ordinal, pattern, parity, mask, minutes, retired);

    private static PlannedSeries Wanted(int ordinal, string pattern = "weekly", string parity = "free", WeekMask? mask = null, int minutes = 80) =>
        new(ordinal, pattern, parity, mask, minutes);

    [Fact]
    public void AVanishedOrdinalIsRemovedAndAnUnchangedOneIsKept()
    {
        var plan = SeriesRegeneration.Plan([Stored(1), Stored(2)], [Wanted(1)], NothingPlaced);

        plan.Kept.Should().Equal(1);
        plan.Removed.Should().Equal(2);
        plan.Updated.Should().BeEmpty();
        plan.Added.Should().BeEmpty();
        plan.Conflicts.Should().BeEmpty();
        plan.CanApply.Should().BeTrue();
    }

    [Fact]
    public void TheSameOrdinalWithOtherValuesIsUpdatedInPlaceAndANewOrdinalIsAdded()
    {
        var plan = SeriesRegeneration.Plan([Stored(1)], [Wanted(1, "biweekly", "odd"), Wanted(2, "biweekly", "odd")], NothingPlaced);

        plan.Updated.Should().ContainSingle().Which.Should().Match<SeriesUpdate>(u => u.New.Ordinal == 1 && u.Old.Pattern == "weekly" && u.New.Pattern == "biweekly" && u.New.Parity == "odd");
        plan.Added.Should().ContainSingle().Which.Should().Match<SeriesAddition>(a => a.Series.Ordinal == 2 && !a.Revives);
        plan.Kept.Should().BeEmpty();
        plan.Removed.Should().BeEmpty();
    }

    [Fact]
    public void TheSameInputTwiceKeepsEverySeriesAndWritesNothing()
    {
        ExistingSeries[] stored = [Stored(1), Stored(2, "custom", mask: WeekMask.Range(1, 3))];
        PlannedSeries[] derived = [Wanted(1), Wanted(2, "custom", mask: WeekMask.Range(1, 3))];

        var plan = SeriesRegeneration.Plan(stored, derived, NothingPlaced);

        plan.Kept.Should().Equal(1, 2);
        plan.IsUnchanged.Should().BeTrue();
    }

    [Fact]
    public void RemovingAnOrdinalSomethingIsPlacedOnIsAConflictThatNamesIt()
    {
        var plan = SeriesRegeneration.Plan([Stored(1), Stored(2), Stored(3)], [Wanted(1)], new HashSet<int> { 2 });

        plan.Removed.Should().Equal(2, 3);
        plan.Conflicts.Should().Equal(2);
        plan.CanApply.Should().BeFalse();
    }

    [Fact]
    public void APlacedOrdinalThatStaysIsNoConflictEvenWhenItsValuesChange()
    {
        var plan = SeriesRegeneration.Plan([Stored(1)], [Wanted(1, mask: null, minutes: 55)], new HashSet<int> { 1 });

        plan.Updated.Should().ContainSingle();
        plan.Conflicts.Should().BeEmpty();
    }

    [Fact]
    public void ARetiredSeriesOfAWantedOrdinalIsTakenBackAndOneOfAnUnwantedOrdinalIsLeftAlone()
    {
        var plan = SeriesRegeneration.Plan([Stored(1, retired: true), Stored(2, retired: true)], [Wanted(1)], new HashSet<int> { 2 });

        plan.Added.Should().ContainSingle().Which.Should().Match<SeriesAddition>(a => a.Series.Ordinal == 1 && a.Revives);
        plan.Removed.Should().BeEmpty();
        plan.Conflicts.Should().BeEmpty();
    }

    [Fact]
    public void AChangedMaskOrLengthCountsAsAChange()
    {
        var plan = SeriesRegeneration.Plan(
            [Stored(1, "custom", mask: WeekMask.Range(1, 3)), Stored(2)],
            [Wanted(1, "custom", mask: WeekMask.Range(1, 4)), Wanted(2, minutes: 55)],
            NothingPlaced);

        plan.Updated.Select(u => u.New.Ordinal).Should().Equal(1, 2);
        plan.Kept.Should().BeEmpty();
    }

    [Fact]
    public void NothingDerivedRemovesEveryActiveSeries()
    {
        var plan = SeriesRegeneration.Plan([Stored(1), Stored(2)], [], NothingPlaced);

        plan.Removed.Should().Equal(1, 2);
    }
}
