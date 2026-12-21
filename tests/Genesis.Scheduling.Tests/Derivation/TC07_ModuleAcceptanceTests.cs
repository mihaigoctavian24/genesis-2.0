using Genesis.Scheduling.Derivation;
using static Genesis.Scheduling.Tests.Derivation.DerivationTestSupport;

namespace Genesis.Scheduling.Tests.Derivation;

// Deferred (D-34): TC-07 steps 3-6 (engine, publication) belong to phases 8 and 11.
public sealed class TC07_ModuleAcceptanceTests
{
    private const int Formations = 3;

    [Fact]
    public void TC_07_step1_FULL_course_and_three_formations_give_4_weekly()
    {
        var all = new List<DerivedSeries>(Ok(Full, 14));
        for (var i = 0; i < Formations; i++)
        {
            all.AddRange(Ok(Full, 14));
        }

        all.Should().HaveCount(4);
        all.Should().OnlyContain(s => s.Pattern == SeriesPattern.Weekly && s.MaskDomain[0].Bits == 0x3FFF);
    }

    [Fact]
    public void TC_07_step2_M1_course_14_is_two_weekly()
    {
        var series = Ok(M1, 14);
        series.Should().HaveCount(2);
        series.Should().OnlyContain(s => s.MaskDomain[0].Bits == 0x007F);
    }

    [Fact]
    public void TC_07_step2_M1_each_formation_14_is_two_weekly()
    {
        for (var i = 0; i < Formations; i++)
        {
            var series = Ok(M1, 14);
            series.Should().HaveCount(2);
            series.Should().OnlyContain(s => s.Pattern == SeriesPattern.Weekly && s.MaskDomain[0].Bits == 0x007F);
        }
    }

    [Fact]
    public void TC_07_step2_M1_total_is_8_series_on_0x007F()
    {
        var all = new List<DerivedSeries>(Ok(M1, 14));
        for (var i = 0; i < Formations; i++)
        {
            all.AddRange(Ok(M1, 14));
        }

        all.Should().HaveCount(8);
        all.Should().OnlyContain(s => s.MaskDomain[0].Bits == 0x007F);
    }
}
