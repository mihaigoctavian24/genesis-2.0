using FsCheck.Fluent;
using Genesis.Scheduling.Derivation;

namespace Genesis.Scheduling.Tests.Generators;

public sealed class ComponentGeneratorsTests
{
    private const int Samples = 500;

    [Fact]
    public void Contiguous_cases_are_valid_and_contiguous() =>
        ComponentGenerators.ContiguousCases.Sample(Samples).Should().OnlyContain(c =>
            c.SessionCount >= 1 && c.SessionCount <= 4 * c.Period.Count && !c.Period.IsEmpty
            && c.Period.Bits >> 63 == 0 && c.Contiguous
            && c.Period.Weeks().Last() - c.Period.Weeks().First() + 1 == c.Period.Count);

    [Fact]
    public void Arbitrary_cases_are_valid() =>
        ComponentGenerators.ArbitraryCases.Sample(Samples).Should().OnlyContain(c =>
            c.SessionCount >= 1 && c.SessionCount <= 4 * c.Period.Count && !c.Period.IsEmpty && c.Period.Bits >> 63 == 0);

    [Fact]
    public void Any_cases_cover_both_period_kinds()
    {
        var cases = ComponentGenerators.AnyCases.Sample(Samples);
        cases.Should().Contain(c => c.Contiguous);
        cases.Should().Contain(c => !c.Contiguous);
    }

    [Fact]
    public void Cases_cover_fixed_parities_and_explicit_masks()
    {
        var cases = ComponentGenerators.AnyCases.Sample(Samples);
        cases.Should().Contain(c => c.Parity == ParityChoice.Odd);
        cases.Should().Contain(c => c.Parity == ParityChoice.Even);
        cases.Should().Contain(c => c.ExplicitMask == null);
        cases.Should().Contain(c => c.ExplicitMask != null && !c.ExplicitMask.Value.IsEmpty && c.ExplicitMask.Value.IsSubsetOf(c.Period));
        cases.Should().Contain(c => c.ExplicitMask != null && !c.ExplicitMask.Value.IsSubsetOf(c.Period));
    }

    [Fact]
    public void Shrinking_keeps_cases_valid()
    {
        foreach (var c in ComponentGenerators.AnyCases.Sample(100))
        {
            ComponentGenerators.Shrink(c).Should().OnlyContain(s =>
                s.SessionCount >= 1 && s.SessionCount <= 4 * s.Period.Count && !s.Period.IsEmpty
                && (!s.Contiguous || s.Period.Weeks().Last() - s.Period.Weeks().First() + 1 == s.Period.Count));
        }
    }
}
