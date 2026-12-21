using Genesis.Scheduling.Model;

namespace Genesis.Scheduling.Tests.Model;

public sealed class TC02_WeekMaskTests
{
    private static readonly int[] SampleWeeks = [1, 7];

    [Theory]
    [InlineData(0)]
    [InlineData(64)]
    [InlineData(-1)]
    public void TC_02_week_outside_1_to_63_is_refused(int week)
    {
        var act = () => WeekMask.FromWeek(week);
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData(1, 0x1UL)]
    [InlineData(14, 0x2000UL)]
    [InlineData(63, 0x4000000000000000UL)]
    public void TC_02_single_week_sets_bit_week_minus_one(int week, ulong bits) =>
        WeekMask.FromWeek(week).Bits.Should().Be(bits);

    [Fact]
    public void TC_02_week_63_converts_to_a_positive_int64() =>
        WeekMask.FromWeek(63).ToInt64().Should().BePositive();

    [Fact]
    public void TC_02_bit_63_is_refused_by_the_constructor()
    {
        var act = () => new WeekMask(1UL << 63);
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void TC_02_default_value_is_the_empty_mask() => default(WeekMask).Should().Be(WeekMask.Empty);

    [Fact]
    public void TC_02_negative_int64_is_refused()
    {
        var act = () => WeekMask.FromInt64(-1);
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void TC_02_int64_max_is_all_weeks() =>
        WeekMask.FromInt64(long.MaxValue).Bits.Should().Be(0x7FFFFFFFFFFFFFFFUL);

    [Theory]
    [InlineData(1, 14, 0x3FFFUL)]
    [InlineData(1, 7, 0x007FUL)]
    [InlineData(8, 14, 0x3F80UL)]
    [InlineData(1, 10, 0x03FFUL)]
    [InlineData(1, 63, 0x7FFFFFFFFFFFFFFFUL)]
    public void TC_02_range_sets_the_contiguous_weeks(int first, int last, ulong bits) =>
        WeekMask.Range(first, last).Bits.Should().Be(bits);

    [Theory]
    [InlineData(0, 3)]
    [InlineData(5, 4)]
    [InlineData(1, 64)]
    public void TC_02_range_with_bad_bounds_is_refused(int first, int last)
    {
        var act = () => WeekMask.Range(first, last);
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void TC_02_odd_and_even_split_a_14_week_semester()
    {
        WeekMask.Odd(14).Bits.Should().Be(0x1555UL);
        WeekMask.Even(14).Bits.Should().Be(0x2AAAUL);
        (WeekMask.Odd(14) & WeekMask.Range(1, 7)).Bits.Should().Be(0x55UL);
        (WeekMask.Even(14) & WeekMask.Range(8, 14)).Bits.Should().Be(0x2A80UL);
    }

    [Fact]
    public void TC_02_odd_and_even_bounds_are_validated()
    {
        WeekMask.Odd(0).Should().Be(WeekMask.Empty);
        WeekMask.Odd(63).Count.Should().Be(32);
        WeekMask.Even(63).Count.Should().Be(31);
        var act = () => WeekMask.Odd(64);
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void TC_02_complement_keeps_bit_63_clear() => (~WeekMask.Empty).Bits.Should().Be(WeekMask.AllWeeks);

    [Fact]
    public void TC_02_except_and_within_are_period_relative()
    {
        WeekMask.Range(1, 14).Except(WeekMask.Odd(14)).Should().Be(WeekMask.Even(14));
        WeekMask.Odd(63).Within(WeekMask.Range(1, 7)).Bits.Should().Be(0x55UL);
    }

    [Fact]
    public void TC_02_hex_form_is_canonical()
    {
        WeekMask.Range(1, 14).ToHex().Should().Be("0x3FFF");
        WeekMask.Empty.ToHex().Should().Be("0x0");
    }

    [Fact]
    public void TC_02_weeks_are_listed_ascending_and_one_based()
    {
        new WeekMask(0x41).Weeks().Should().Equal(1, 7);
        new WeekMask(0x41).FirstWeek.Should().Be(1);
        new WeekMask(0x41).LastWeek.Should().Be(7);
        WeekMask.Empty.FirstWeek.Should().BeNull();
        WeekMask.Empty.LastWeek.Should().BeNull();
    }

    [Fact]
    public void TC_02_from_weeks_builds_the_union_from_a_sequence_or_a_span()
    {
        WeekMask.FromWeeks(SampleWeeks).Bits.Should().Be(0x41UL);
        WeekMask.FromWeeks(SampleWeeks.AsSpan()).Bits.Should().Be(0x41UL);
    }

    [Fact]
    public void TC_02_membership_and_subset_queries()
    {
        var mask = WeekMask.Range(1, 7);
        mask.Contains(7).Should().BeTrue();
        mask.Contains(8).Should().BeFalse();
        mask.Contains(0).Should().BeFalse();
        mask.Contains(64).Should().BeFalse();
        WeekMask.FromWeek(3).IsSubsetOf(mask).Should().BeTrue();
        mask.IsSubsetOf(WeekMask.FromWeek(3)).Should().BeFalse();
        mask.Overlaps(WeekMask.Range(7, 9)).Should().BeTrue();
        mask.Overlaps(WeekMask.Range(8, 9)).Should().BeFalse();
        WeekMask.Empty.IsEmpty.Should().BeTrue();
    }
}
