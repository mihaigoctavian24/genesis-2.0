using Genesis.Api.Modules.Academic.Application;

namespace Genesis.Api.Tests.Academic;

public sealed class CapacityWarningsTests
{
    [Fact]
    public void ASectionOf212WithALargestRoomOf180IsWarnedWithBothWaysOut()
    {
        var warning = CapacityWarnings.Evaluate("Seria A", 212, 180);

        warning.Should().NotBeNull();
        warning!.Code.Should().Be("academic.section.capacity_exceeded");
        warning.Data.GetProperty("sectionLabel").GetString().Should().Be("Seria A");
        warning.Data.GetProperty("expectedSize").GetInt32().Should().Be(212);
        warning.Data.GetProperty("largestRoom").GetInt32().Should().Be(180);
        warning.Data.GetProperty("suggestions").EnumerateArray().Select(e => e.GetString()).Should().Equal("split_section", "virtual_room");
    }

    [Theory]
    [InlineData(150, 180)]
    [InlineData(180, 180)]
    public void ASectionThatFitsHasNoWarning(int size, int room)
    {
        CapacityWarnings.Evaluate("Seria A", size, room).Should().BeNull();
    }

    [Fact]
    public void WithoutAnyRoomOfTheTypesThereIsNothingToCompareWith()
    {
        CapacityWarnings.Evaluate("Seria A", 212, null).Should().BeNull();
    }
}
