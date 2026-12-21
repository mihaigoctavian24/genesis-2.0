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

    [Theory]
    [InlineData("approved")]
    [InlineData("revocation_pending")]
    public async Task A_decided_override_keeps_its_subject_type_and_semester(string status)
    {
        // A-WR-04: the commitments an override covers are checked only when they are written, so its coverage cannot change later.
        await using var s = await fixture.BeginAsync(DatabaseRoles.Api);
        await s.SetContextAsync(Sc.User1, [], ["dean_office"]);
        Guid overrideId;
        await using (var setup = await fixture.BeginAsync(DatabaseRoles.Migrator))
        {
            var group = await Sc.NewLeafGroupAsync(setup);
            var series = await Sc.NewSeriesAsync(setup);
            overrideId = await Sc.NewGroupOverrideAsync(setup, series, Sc.Series2, 4, group, status);
            await setup.CommitAsync();
        }

        await s.ExpectErrorAsync(
            "23514", "constraint_override_subject_frozen",
            "UPDATE constraint_override SET subject = jsonb_set(subject, '{weeks_mask}', '255') WHERE id = $1", overrideId);
        await s.ExpectErrorAsync(
            "23514", "constraint_override_subject_frozen",
            "UPDATE constraint_override SET semester_id = $2 WHERE id = $1", overrideId, Sc.ArchivedSemester);
        (await s.ExecAsync("UPDATE constraint_override SET decision_note = 'noted' WHERE id = $1", overrideId)).Should().Be(1);
    }

    [Fact]
    public async Task A_requested_override_may_still_change_its_subject()
    {
        await using var s = await fixture.BeginAsync(DatabaseRoles.Migrator);
        var group = await Sc.NewLeafGroupAsync(s);
        var series = await Sc.NewSeriesAsync(s);
        var overrideId = await Sc.NewGroupOverrideAsync(s, series, Sc.Series2, 4, group, "requested");
        (await s.ExecAsync("UPDATE constraint_override SET subject = jsonb_set(subject, '{weeks_mask}', '255') WHERE id = $1", overrideId)).Should().Be(1);
    }
}
