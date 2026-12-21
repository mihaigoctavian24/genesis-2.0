using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Registry;

public sealed class OverrideRulesTests(ScenarioFixture fixture) : IClassFixture<ScenarioFixture>
{
    private Scenario Sc => fixture.Data;

    [Fact]
    public async Task TC44_override_id_on_a_room_commitment_is_refused()
    {
        await using var s = await fixture.BeginAsync(DatabaseRoles.Migrator);
        await s.LockAsync(Sc.OpenSemester);
        var group = await Sc.NewLeafGroupAsync(s);
        var series = await Sc.NewSeriesAsync(s);
        var overrideId = await Sc.NewGroupOverrideAsync(s, series, Sc.Series2, 4, group, "approved");
        await s.ExpectErrorAsync(
            "23514", "commitment_override_group_ck",
            "INSERT INTO commitment (id, resource_kind, room_id, during, status, source_kind, booking_id, semester_id, override_id) " +
            "VALUES ($1, 'room', $2, tstzrange($3, $4, '[)'), 'confirmed', 'event', $5, $6, $7)",
            Guid.CreateVersion7(), Sc.Room2, SqlHelpers.At(11, 10, 0), SqlHelpers.At(11, 11, 20), Sc.EventBooking, Sc.OpenSemester, overrideId);
    }

    [Fact]
    public async Task TC44_override_id_on_a_teacher_commitment_is_refused()
    {
        await using var s = await fixture.BeginAsync(DatabaseRoles.Migrator);
        await s.LockAsync(Sc.OpenSemester);
        var group = await Sc.NewLeafGroupAsync(s);
        var series = await Sc.NewSeriesAsync(s);
        var overrideId = await Sc.NewGroupOverrideAsync(s, series, Sc.Series2, 4, group, "approved");
        await s.ExpectErrorAsync(
            "23514", "commitment_override_group_ck",
            "INSERT INTO commitment (id, resource_kind, teacher_id, during, status, source_kind, booking_id, semester_id, override_id) " +
            "VALUES ($1, 'teacher', $2, tstzrange($3, $4, '[)'), 'confirmed', 'event', $5, $6, $7)",
            Guid.CreateVersion7(), Sc.Teacher1, SqlHelpers.At(11, 10, 0), SqlHelpers.At(11, 11, 20), Sc.EventBooking, Sc.OpenSemester, overrideId);
    }

    [Fact]
    public async Task TC44_override_id_on_a_group_commitment_is_accepted()
    {
        await using var s = await fixture.BeginAsync(DatabaseRoles.Migrator);
        await s.LockAsync(Sc.OpenSemester);
        var group = await Sc.NewLeafGroupAsync(s);
        var series = await Sc.NewSeriesAsync(s);
        var overrideId = await Sc.NewGroupOverrideAsync(s, series, Sc.Series2, 4, group, "approved");
        await Sc.InsertCommitmentAsync(s, "group", group, SqlHelpers.At(11, 10, 0), SqlHelpers.At(11, 11, 20), overrideId: overrideId);
    }
}
