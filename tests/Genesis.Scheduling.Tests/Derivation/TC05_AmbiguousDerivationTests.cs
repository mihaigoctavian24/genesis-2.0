using Genesis.Scheduling.Derivation;
using static Genesis.Scheduling.Tests.Derivation.DerivationTestSupport;

namespace Genesis.Scheduling.Tests.Derivation;

// Deferred (D-34): TC-05 step 5 (preflight report) belongs to a later phase.
public sealed class TC05_AmbiguousDerivationTests
{
    [Fact]
    public void TC_05_N10_W14_is_an_ambiguous_custom_series_on_0x36DB()
    {
        var s = Ok(Full, 10).Should().ContainSingle().Subject;
        s.Pattern.Should().Be(SeriesPattern.Custom);
        s.Ambiguous.Should().BeTrue();
        Domain(s).Should().Equal(0x36DBUL);
    }

    [Fact]
    public void TC_05_N2_in_M1_is_an_ambiguous_custom_series_on_0x41()
    {
        var s = Ok(M1, 2).Should().ContainSingle().Subject;
        s.Ambiguous.Should().BeTrue();
        Domain(s).Should().Equal(0x41UL);
    }

    [Fact]
    public void TC_05_ambiguous_series_comes_after_the_weekly_ones()
    {
        var series = Ok(Full, 24);
        series.Should().HaveCount(2);
        series[0].Pattern.Should().Be(SeriesPattern.Weekly);
        series[1].Ambiguous.Should().BeTrue();
        series[1].Ordinal.Should().Be(2);
        series[1].MaskDomain[0].Count.Should().Be(10);
    }

    [Fact]
    public void TC_05_derivation_gives_the_golden_mask_on_another_thread_and_culture()
    {
        var result = DeriveOnAnotherThreadAndCulture(new DerivationRequest(10, Full, RecurrencePolicy.Derived));

        var s = result.Series.Should().ContainSingle().Subject;
        (s.Ordinal, s.Pattern, s.Ambiguous).Should().Be((1, SeriesPattern.Custom, true));
        Domain(s).Should().Equal(0x36DBUL);
    }
}
