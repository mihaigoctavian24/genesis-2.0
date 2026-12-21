using FsCheck.Fluent;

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
}
