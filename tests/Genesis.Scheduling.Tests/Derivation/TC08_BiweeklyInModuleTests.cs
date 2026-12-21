using Genesis.Scheduling.Derivation;
using static Genesis.Scheduling.Tests.Derivation.DerivationTestSupport;

namespace Genesis.Scheduling.Tests.Derivation;

public sealed class TC08_BiweeklyInModuleTests
{
    [Fact]
    public void TC_08_biweekly_in_M1_without_count_is_odd_0x55()
    {
        var s = Ok(M1, 4, RecurrencePolicy.Biweekly).Should().ContainSingle().Subject;
        s.Pattern.Should().Be(SeriesPattern.Biweekly);
        Domain(s).Should().Equal(0x55UL);
        s.MaskDomain[0].Count.Should().Be(4);
    }

    [Fact]
    public void TC_08_biweekly_in_M1_fixed_even_is_0x2A()
    {
        var s = Ok(M1, 3, RecurrencePolicy.Biweekly, ParityChoice.Even).Should().ContainSingle().Subject;
        Domain(s).Should().Equal(0x2AUL);
        s.MaskDomain[0].Count.Should().Be(3);
    }

    [Fact]
    public void TC_08_biweekly_in_M2_is_even_0x2A80()
    {
        var s = Ok(M2, 4, RecurrencePolicy.Biweekly).Should().ContainSingle().Subject;
        Domain(s).Should().Equal(0x2A80UL);
        s.MaskDomain[0].Count.Should().Be(4);
    }

    [Fact]
    public void TC_08_biweekly_in_M2_fixed_odd_is_0x1500()
    {
        var s = Ok(M2, 3, RecurrencePolicy.Biweekly, ParityChoice.Odd).Should().ContainSingle().Subject;
        Domain(s).Should().Equal(0x1500UL);
    }

    [Fact]
    public void TC_08_derived_N4_on_M1_is_0x55()
    {
        var s = Ok(M1, 4).Should().ContainSingle().Subject;
        s.Pattern.Should().Be(SeriesPattern.Biweekly);
        Domain(s).Should().Equal(0x55UL);
    }

    [Fact]
    public void TC_08_derived_N3_on_M1_is_0x2A()
    {
        var s = Ok(M1, 3).Should().ContainSingle().Subject;
        Domain(s).Should().Equal(0x2AUL);
    }
}
