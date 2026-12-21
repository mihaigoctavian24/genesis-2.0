using Genesis.Scheduling.Derivation;
using Genesis.Scheduling.Display;
using Genesis.Scheduling.Model;
using static Genesis.Scheduling.Tests.Derivation.DerivationTestSupport;

namespace Genesis.Scheduling.Tests.Derivation;

/// <summary>
/// D-08, decided: on a non-contiguous delivery period, "every other week" (case B and the explicit biweekly policy) uses
/// the absolute parity of the semester's week numbers, not alternation within the period's own ordered weeks. On the
/// period {1, 2, 4, 5} the odd option is {1, 5}: two weeks four apart, shown as biweekly odd, not as custom.
/// </summary>
public sealed class D08_NonContiguousParityTests
{
    // Weeks 1, 2, 4 and 5: week 3 is left out.
    private static readonly WeekMask Gapped = WeekMask.FromWeeks([1, 2, 4, 5]);
    private static readonly WeekMask OddOfGapped = WeekMask.FromWeeks([1, 5]);
    private static readonly WeekMask EvenOfGapped = WeekMask.FromWeeks([2, 4]);

    [Fact]
    public void D_08_the_masks_of_the_example_are_0x1B_0x11_and_0x0A()
    {
        Gapped.Bits.Should().Be(0x1BUL);
        OddOfGapped.Bits.Should().Be(0x11UL);
        EvenOfGapped.Bits.Should().Be(0x0AUL);
    }

    [Fact]
    public void D_08_derived_N2_on_weeks_1_2_4_5_is_case_B_with_the_absolute_parities_1_5_and_2_4()
    {
        var s = Ok(Gapped, 2).Should().ContainSingle().Subject;

        s.Pattern.Should().Be(SeriesPattern.Biweekly);
        s.Ambiguous.Should().BeFalse();
        Domain(s).Should().Equal(0x11UL, 0x0AUL);
    }

    [Fact]
    public void D_08_biweekly_fixed_odd_on_weeks_1_2_4_5_is_weeks_1_and_5_not_1_and_4()
    {
        var s = Ok(Gapped, 2, RecurrencePolicy.Biweekly, ParityChoice.Odd).Should().ContainSingle().Subject;

        s.Pattern.Should().Be(SeriesPattern.Biweekly);
        Domain(s).Should().Equal([0x11UL], because: "weeks 1 and 4 would be alternation within the period, which D-08 does not use");
    }

    [Fact]
    public void D_08_biweekly_without_parity_on_weeks_1_2_4_5_offers_both_absolute_parities()
    {
        var s = Ok(Gapped, 2, RecurrencePolicy.Biweekly).Should().ContainSingle().Subject;

        Domain(s).Should().Equal(0x11UL, 0x0AUL);
    }

    [Fact]
    public void D_08_the_series_on_weeks_1_and_5_is_shown_as_biweekly_odd_of_its_period()
    {
        RecurrenceBadge.Derive(OddOfGapped, Gapped, "P1", 1)
            .Should().Be(new RecurrenceBadge(BadgeKind.Biweekly, RecurrenceBadge.OddParity, "P1", 2, null, false));
    }
}
