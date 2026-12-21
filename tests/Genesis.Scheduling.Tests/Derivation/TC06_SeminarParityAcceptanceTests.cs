using Genesis.Scheduling.Derivation;
using static Genesis.Scheduling.Tests.Derivation.DerivationTestSupport;

namespace Genesis.Scheduling.Tests.Derivation;

// Deferred (D-34): TC-06 steps 5-6 (engine, publication) belong to phases 8 and 11.
public sealed class TC06_SeminarParityAcceptanceTests
{
    [Fact]
    public void TC_06_step2_FULL_course_7_is_one_biweekly()
    {
        var s = Ok(Full, 7).Should().ContainSingle().Subject;
        s.Pattern.Should().Be(SeriesPattern.Biweekly);
        s.Ambiguous.Should().BeFalse();
        Domain(s).Should().Equal(0x1555UL, 0x2AAAUL);
        s.MaskDomain.Should().OnlyContain(m => m.Count == 7);
    }

    [Fact]
    public void TC_06_step2_FULL_seminar_14_is_one_weekly()
    {
        var s = Ok(Full, 14).Should().ContainSingle().Subject;
        s.Pattern.Should().Be(SeriesPattern.Weekly);
        Domain(s).Should().Equal(0x3FFFUL);
        s.MaskDomain[0].Count.Should().Be(14);
    }

    [Fact]
    public void TC_06_step3_M1_course_7_is_one_weekly()
    {
        var s = Ok(M1, 7).Should().ContainSingle().Subject;
        s.Pattern.Should().Be(SeriesPattern.Weekly);
        Domain(s).Should().Equal(0x007FUL);
        s.MaskDomain[0].Count.Should().Be(7);
    }

    [Fact]
    public void TC_06_step3_M1_seminar_14_is_two_weekly()
    {
        var series = Ok(M1, 14);
        series.Should().HaveCount(2);
        series.Select(s => s.Ordinal).Should().Equal(1, 2);
        series.Should().OnlyContain(s => s.Pattern == SeriesPattern.Weekly && s.MaskDomain[0].Bits == 0x007F);
        series.Sum(s => s.MaskDomain[0].Count).Should().Be(14);
    }

    [Fact]
    public void TC_06_step4_M2_course_7_is_one_weekly()
    {
        var s = Ok(M2, 7).Should().ContainSingle().Subject;
        s.Pattern.Should().Be(SeriesPattern.Weekly);
        Domain(s).Should().Equal(0x3F80UL);
    }

    [Fact]
    public void TC_06_step4_M2_seminar_14_is_two_weekly()
    {
        var series = Ok(M2, 14);
        series.Should().HaveCount(2);
        series.Should().OnlyContain(s => s.Pattern == SeriesPattern.Weekly && s.MaskDomain[0].Bits == 0x3F80);
        series.Sum(s => s.MaskDomain[0].Count).Should().Be(14);
    }
}
