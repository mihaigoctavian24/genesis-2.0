using Genesis.Scheduling.Display;

namespace Genesis.Scheduling.Tests.Display;

public sealed class TC11_DisplayVectorsTests
{
    public static IEnumerable<TheoryDataRow<string>> VectorIds() => DisplayVectors.Ids();

    [Theory]
    [MemberData(nameof(VectorIds))]
    public void TC_11_badge_matches_the_shared_vector(string id)
    {
        var vector = DisplayVectors.ById(id);

        var badge = RecurrenceBadge.Derive(vector.Mask, vector.PeriodMask, vector.PeriodCode, vector.Meeting);

        badge.Should().Be(new RecurrenceBadge(
            Enum.Parse<BadgeKind>(vector.Kind, ignoreCase: true),
            vector.Parity,
            vector.BadgePeriod,
            vector.WeekCount,
            vector.SingleWeek,
            vector.Doubled));
    }

    [Theory]
    [MemberData(nameof(VectorIds))]
    public void TC_11_strip_matches_the_shared_vector(string id)
    {
        var vector = DisplayVectors.ById(id);

        var strip = WeekStrip.Derive(vector.Mask, vector.Weeks, vector.PeriodCode);

        strip.Cells.Select(c => c ? 1 : 0).Should().Equal(vector.Cells);
        strip.ModuleSeparatorAfter.Should().Be(vector.ModuleSeparatorAfter);
    }
}
