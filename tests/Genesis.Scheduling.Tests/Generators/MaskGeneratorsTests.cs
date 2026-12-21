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
    public void Any_mask_covers_both_empty_range_and_varied_values() =>
        MaskGenerators.AnyMask.Sample(Samples).Select(m => m.Bits).Distinct().Count().Should().BeGreaterThan(Samples / 2);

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
