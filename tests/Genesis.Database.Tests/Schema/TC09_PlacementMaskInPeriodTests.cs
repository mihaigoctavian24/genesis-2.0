using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Schema;

/// <summary>
/// TC-09 (SRS-DAT-05): a placement's week mask must lie inside the weeks of its offering's delivery period. The period
/// of the scenario is M1, weeks 1..7 (mask 0x007F); 0x00FF reaches week 8.
/// </summary>
public sealed class TC09_PlacementMaskInPeriodTests(ScenarioFixture fixture) : IClassFixture<ScenarioFixture>
{
    private const string InsertPlacement =
        "INSERT INTO placement (version_id, meeting_series_id, faculty_id, day_of_week, start_time, duration_minutes, room_id, week_mask, placed_by) " +
        "VALUES ($1, $2, $3, 1, '08:00'::time, 80, $4, $5, 'manual')";

    private Scenario Sc => fixture.Data;

    [Fact]
    public async Task TC_09_placement_mask_0x00FF_outside_M1_is_refused_by_the_placement_guard()
    {
        await using var s = await fixture.BeginAsync(DatabaseRoles.Migrator);

        await s.ExpectErrorAsync("23514", "placement_mask_in_period", InsertPlacement, Sc.Version1, Sc.Series1, Sc.F1, Sc.Room1, 0x00FFL);
        (await s.ExecAsync(InsertPlacement, Sc.Version1, Sc.Series1, Sc.F1, Sc.Room1, 0x007FL)).Should().Be(1);
    }
}
