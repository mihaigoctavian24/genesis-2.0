using Genesis.Scheduling.Derivation;
using static Genesis.Scheduling.Tests.Derivation.DerivationTestSupport;

namespace Genesis.Scheduling.Tests.Derivation;

// Deferred (D-34): TC-04 has no engine or publication steps.
public sealed class TC04_DerivationShapeTests
{
    [Fact]
    public void TC_04_N7_W14_is_one_biweekly_with_both_parities()
    {
        var s = Ok(Full, 7).Should().ContainSingle().Subject;
        s.Pattern.Should().Be(SeriesPattern.Biweekly);
        s.Ambiguous.Should().BeFalse();
        Domain(s).Should().Equal(0x1555UL, 0x2AAAUL);
    }

    [Fact]
    public void TC_04_N14_W14_is_one_weekly()
    {
        var s = Ok(Full, 14).Should().ContainSingle().Subject;
        s.Pattern.Should().Be(SeriesPattern.Weekly);
        Domain(s).Should().Equal(0x3FFFUL);
    }

    [Fact]
    public void TC_04_N21_W14_is_one_weekly_then_one_biweekly()
    {
        var series = Ok(Full, 21);
        series.Should().HaveCount(2);
        series[0].Pattern.Should().Be(SeriesPattern.Weekly);
        series[0].Ordinal.Should().Be(1);
        Domain(series[0]).Should().Equal(0x3FFFUL);
        series[1].Pattern.Should().Be(SeriesPattern.Biweekly);
        series[1].Ordinal.Should().Be(2);
        Domain(series[1]).Should().Equal(0x1555UL, 0x2AAAUL);
    }

    [Theory]
    [InlineData(28, 2)]
    [InlineData(42, 3)]
    [InlineData(56, 4)]
    public void TC_04_multiples_of_14_are_that_many_weekly_series(int n, int count)
    {
        var series = Ok(Full, n);
        series.Should().HaveCount(count);
        series.Should().OnlyContain(s => s.Pattern == SeriesPattern.Weekly && s.MaskDomain.Length == 1 && s.MaskDomain[0].Bits == 0x3FFF);
        series.Select(s => s.Ordinal).Should().Equal(Enumerable.Range(1, count));
    }

    [Theory]
    [InlineData(14, 2, 0x007FUL)]
    [InlineData(21, 3, 0x007FUL)]
    public void TC_04_M1_is_weekly_series_on_the_module(int n, int count, ulong mask)
    {
        var series = Ok(M1, n);
        series.Should().HaveCount(count);
        series.Should().OnlyContain(s => s.MaskDomain[0].Bits == mask);
    }

    [Fact]
    public void TC_04_N21_M2_is_three_weekly_series_on_the_second_module()
    {
        var series = Ok(M2, 21);
        series.Should().HaveCount(3);
        series.Should().OnlyContain(s => s.Pattern == SeriesPattern.Weekly && s.MaskDomain[0].Bits == 0x3F80);
    }
}
