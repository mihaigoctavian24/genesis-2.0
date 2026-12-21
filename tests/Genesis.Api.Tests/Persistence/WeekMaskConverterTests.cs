using Genesis.Api.Infrastructure.Persistence;
using Genesis.Scheduling.Model;

namespace Genesis.Api.Tests.Persistence;

public sealed class WeekMaskConverterTests
{
    private static readonly WeekMaskConverter Converter = new();

    private static long ToProvider(WeekMask mask) => (long)Converter.ConvertToProvider(mask)!;

    private static WeekMask FromProvider(long value) => (WeekMask)Converter.ConvertFromProvider(value)!;

    [Fact]
    public void FourteenWeeksMapToTheLowFourteenBits() => ToProvider(WeekMask.Range(1, 14)).Should().Be(0x3FFF);

    [Fact]
    public void WeekSixtyThreeSurvivesTheRoundTrip()
    {
        FromProvider(0x4000000000000000).Should().Be(WeekMask.FromWeek(63));
        ToProvider(WeekMask.FromWeek(63)).Should().Be(0x4000000000000000);
    }

    [Fact]
    public void EveryMaskShapeRoundTrips()
    {
        foreach (var mask in new[] { WeekMask.Empty, WeekMask.All, WeekMask.Odd(14), WeekMask.Even(14), WeekMask.FromWeek(1) })
        {
            FromProvider(ToProvider(mask)).Should().Be(mask);
        }
    }

    [Fact]
    public void ANegativeColumnValueIsRefused()
    {
        var read = () => FromProvider(-1);
        read.Should().Throw<ArgumentOutOfRangeException>();
    }
}
