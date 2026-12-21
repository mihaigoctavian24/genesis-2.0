using Genesis.Scheduling.Derivation;
using Genesis.Scheduling.Model;
using static Genesis.Scheduling.Tests.Derivation.DerivationTestSupport;

namespace Genesis.Scheduling.Tests.Derivation;

public sealed class DerivationPolicyTests
{
    [Fact]
    public void Weekly_policy_is_one_weekly_series_on_the_period()
    {
        var s = Ok(M1, 3, RecurrencePolicy.Weekly).Should().ContainSingle().Subject;
        s.Pattern.Should().Be(SeriesPattern.Weekly);
        Domain(s).Should().Equal(0x7FUL);
    }

    [Fact]
    public void Biweekly_with_equal_parities_offers_both_options()
    {
        var s = Ok(Full, 7, RecurrencePolicy.Biweekly).Should().ContainSingle().Subject;
        Domain(s).Should().Equal(0x1555UL, 0x2AAAUL);
    }

    [Fact]
    public void Biweekly_with_unequal_parities_on_a_contiguous_period_takes_the_first_week_parity()
    {
        Domain(Ok(M1, 4, RecurrencePolicy.Biweekly).Single()).Should().Equal(0x55UL);
        Domain(Ok(WeekMask.Range(2, 8), 4, RecurrencePolicy.Biweekly).Single()).Should().Equal(0xAAUL);
    }

    [Fact]
    public void Biweekly_with_unequal_parities_on_a_non_contiguous_period_takes_the_larger_parity()
    {
        var s = Ok(WeekMask.FromWeeks([1, 2, 4, 6]), 3, RecurrencePolicy.Biweekly).Should().ContainSingle().Subject;
        s.MaskDomain.Should().ContainSingle().Which.Weeks().Should().Equal(2, 4, 6);
    }

    [Fact]
    public void Custom_policy_uses_the_explicit_mask()
    {
        var s = Ok(M1, 2, RecurrencePolicy.Custom, explicitMask: new WeekMask(0x41)).Should().ContainSingle().Subject;
        s.Pattern.Should().Be(SeriesPattern.Custom);
        Domain(s).Should().Equal(0x41UL);
    }

    [Fact]
    public void Custom_empty_mask_is_refused()
    {
        var r = SeriesDerivation.Derive(new DerivationRequest(2, M1, RecurrencePolicy.Custom, ExplicitMask: WeekMask.Empty));
        r.Error!.Code.Should().Be("derivation.custom_mask_empty");
    }

    [Fact]
    public void Custom_missing_mask_is_refused()
    {
        var r = SeriesDerivation.Derive(new DerivationRequest(2, M1, RecurrencePolicy.Custom));
        r.Error!.Code.Should().Be("derivation.custom_mask_empty");
    }

    [Fact]
    public void Custom_mask_outside_the_period_is_refused()
    {
        var r = SeriesDerivation.Derive(new DerivationRequest(2, M1, RecurrencePolicy.Custom, ExplicitMask: new WeekMask(0x80)));
        r.Error!.Code.Should().Be("derivation.custom_mask_outside_period");
    }

    [Fact]
    public void Derived_fixed_parity_that_loses_sessions_is_refused()
    {
        var r = SeriesDerivation.Derive(new DerivationRequest(4, M1, RecurrencePolicy.Derived, ParityChoice.Even));
        r.Error!.Code.Should().Be("derivation.parity_count_mismatch");
        r.Series.Should().BeEmpty();
    }

    [Fact]
    public void Derived_fixed_parity_with_matching_count_is_one_biweekly()
    {
        var s = Ok(M1, 3, RecurrencePolicy.Derived, ParityChoice.Even).Should().ContainSingle().Subject;
        Domain(s).Should().Equal(0x2AUL);
    }

    [Fact]
    public void Non_contiguous_period_without_a_parity_fit_is_ambiguous()
    {
        var period = WeekMask.FromWeeks([1, 2, 3, 9]);
        var s = Ok(period, 2).Should().ContainSingle().Subject;
        s.Ambiguous.Should().BeTrue();
        s.MaskDomain[0].Weeks().Should().Equal(1, 9);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    [InlineData(SeriesDerivation.MaxSessionCount + 1)]
    public void Invalid_session_count_is_refused(int n) =>
        SeriesDerivation.Derive(new DerivationRequest(n, Full, RecurrencePolicy.Derived)).Error!.Code
            .Should().Be("derivation.invalid_input");

    [Theory]
    [InlineData(RecurrencePolicy.Derived, 3)]
    [InlineData(RecurrencePolicy.Derived, 4)]
    [InlineData(RecurrencePolicy.Biweekly, 3)]
    [InlineData(RecurrencePolicy.Weekly, 7)]
    public void Undefined_parity_choice_is_refused_as_invalid_input(RecurrencePolicy policy, int n)
    {
        var r = SeriesDerivation.Derive(new DerivationRequest(n, M1, policy, (ParityChoice)7));
        r.Error!.Code.Should().Be("derivation.invalid_input");
        r.Series.Should().BeEmpty();
    }

    [Fact]
    public void Empty_period_is_refused() =>
        SeriesDerivation.Derive(new DerivationRequest(3, WeekMask.Empty, RecurrencePolicy.Derived)).Error!.Code
            .Should().Be("derivation.invalid_input");

    [Theory]
    [InlineData(0)]
    [InlineData(15)]
    public void Uniform_spread_outside_the_period_size_is_refused(int q)
    {
        var act = () => UniformMask.Spread(Full, q);
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Uniform_spread_of_one_is_the_first_week() =>
        UniformMask.Spread(M2, 1).Should().Be(WeekMask.FromWeek(8));
}
