namespace Genesis.Scheduling.Tests.Infrastructure;

public sealed class IterationsTests
{
    [Fact]
    public void Missing_value_gives_the_default_of_1000() => Iterations.Resolve(null).Should().Be(1_000);

    [Theory]
    [InlineData("250", 250)]
    [InlineData("50000", 50_000)]
    [InlineData("1000000", 1_000_000)]
    public void Valid_value_is_used(string raw, int expected) => Iterations.Resolve(raw).Should().Be(expected);

    [Theory]
    [InlineData("0")]
    [InlineData("-3")]
    [InlineData("abc")]
    [InlineData("")]
    [InlineData("2000000")]
    public void Malformed_value_fails_loudly_naming_the_raw_value(string raw)
    {
        var act = () => Iterations.Resolve(raw);
        act.Should().Throw<InvalidOperationException>().WithMessage($"*'{raw}'*");
    }
}
