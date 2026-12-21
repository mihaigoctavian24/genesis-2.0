using FsCheck.Fluent;
using Genesis.Scheduling.Model;

namespace Genesis.Scheduling.Tests.Generators;

public sealed class MaskGeneratorsTests
{
    private const int Samples = 500;

    [Fact]
    public void Any_mask_never_sets_bit_63() =>
        MaskGenerators.AnyMask.Sample(Samples).Should().OnlyContain(m => (m.Bits >> 63) == 0);

    [Fact]
    public void Any_mask_has_varied_values() =>
        MaskGenerators.AnyMask.Sample(Samples).Select(m => m.Bits).Distinct().Count().Should().BeGreaterThan(Samples / 4);

    [Fact]
    public void Any_mask_reaches_the_edge_masks()
    {
        var masks = MaskGenerators.AnyMask.Sample(Samples);
        masks.Should().Contain(WeekMask.Empty);
        masks.Should().Contain(WeekMask.All);
        masks.Should().Contain(m => m.Count == 1);
        masks.Should().Contain(m => m.Count >= 2 && m.Count <= 5);
        masks.Should().Contain(m => m.Contains(63) && m != WeekMask.All);
        masks.Should().Contain(m => m.Contains(62) && !m.Contains(63));
    }

    [Fact]
    public void Mask_shrinking_ends_at_smaller_masks()
    {
        var mask = WeekMask.FromWeeks([3, 40, 63]);
        MaskGenerators.ShrinkMask(mask).Should().Equal(WeekMask.Empty, WeekMask.FromWeeks([3, 40]), WeekMask.FromWeeks([3, 63]), WeekMask.FromWeeks([40, 63]));
        MaskGenerators.ShrinkMask(WeekMask.Empty).Should().BeEmpty();
    }

    [Fact]
    public void Range_with_holes_stays_inside_its_range() =>
        MaskGenerators.RangeWithHoles.Sample(Samples).Should().OnlyContain(m => (m.Bits >> 63) == 0);

    [Fact]
    public void Contiguous_period_is_a_legal_range() =>
        MaskGenerators.Contiguous.Sample(Samples).Should().OnlyContain(c =>
            c.First >= 1 && c.First <= c.Last && c.Last <= 63 && c.Mask == WeekMask.Range(c.First, c.Last));

    [Fact]
    public void Non_empty_mask_is_never_empty() =>
        MaskGenerators.NonEmpty.Sample(Samples).Should().OnlyContain(m => !m.Mask.IsEmpty);

    [Fact]
    public void Single_week_has_count_one() =>
        MaskGenerators.SingleBit.Sample(Samples).Should().OnlyContain(s => s.Mask.Count == 1);

    [Fact]
    public void Week_count_stays_within_1_to_63() =>
        MaskGenerators.Counts.Sample(Samples).Should().OnlyContain(c => c.Value >= 1 && c.Value <= 63);
}
