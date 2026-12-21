using Genesis.Scheduling.Calendar;
using Genesis.Scheduling.Derivation;
using Genesis.Scheduling.Model;
using Genesis.Scheduling.Time;

namespace Genesis.Scheduling.Tests.Model;

/// <summary>Results that hold immutable arrays compare by content, not by array reference.</summary>
public sealed class ValueEqualityTests
{
    [Fact]
    public void Derived_series_built_separately_are_equal()
    {
        var first = new DerivedSeries(1, SeriesPattern.Biweekly, [new WeekMask(0x55), new WeekMask(0x2A)], false);
        var second = new DerivedSeries(1, SeriesPattern.Biweekly, [new WeekMask(0x55), new WeekMask(0x2A)], false);

        (first == second).Should().BeTrue();
        first.GetHashCode().Should().Be(second.GetHashCode());
        (first == second with { MaskDomain = [new WeekMask(0x55)] }).Should().BeFalse();
    }

    [Fact]
    public void Two_proposals_of_the_same_semester_are_equal()
    {
        var vacation = new DateRange(new DateOnly(2027, 4, 26), new DateOnly(2027, 5, 4));
        var first = WeekProposal.Propose(new DateOnly(2027, 2, 22), new DateOnly(2027, 6, 6), [vacation]);
        var second = WeekProposal.Propose(new DateOnly(2027, 2, 22), new DateOnly(2027, 6, 6), [vacation]);

        first.Should().Be(second);
        first.GetHashCode().Should().Be(second.GetHashCode());
        first.Should().NotBe(WeekProposal.Propose(new DateOnly(2027, 2, 22), new DateOnly(2027, 6, 6), []));
    }

    [Fact]
    public void Two_refusals_of_the_same_grid_are_equal()
    {
        var first = TimeGrid.Create(7, new Dictionary<int, DayWindow>(), []);
        var second = TimeGrid.Create(7, new Dictionary<int, DayWindow>(), []);

        first.Should().Be(second);
        first.GetHashCode().Should().Be(second.GetHashCode());
    }
}
