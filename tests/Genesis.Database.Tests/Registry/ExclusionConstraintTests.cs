using Genesis.Database.Tests.Infrastructure;
using Npgsql;

namespace Genesis.Database.Tests.Registry;

public sealed class ExclusionConstraintTests(ScenarioFixture fixture) : IClassFixture<ScenarioFixture>
{
    private const string Overlap = "23P01";
    private const string Constraint = "commitment_no_overlap";

    private Scenario Sc => fixture.Data;

    private static DateTime T(int hour, int minute) => SqlHelpers.At(12, hour, minute);

    private async Task<Session> OwnerWithLockAsync()
    {
        var s = await fixture.BeginAsync(DatabaseRoles.Migrator);
        await s.LockAsync(Sc.OpenSemester);
        return s;
    }

    [Fact]
    public async Task TC43_two_overlapping_room_commitments_are_refused()
    {
        await using var s = await OwnerWithLockAsync();
        var room = await Sc.NewRoomAsync(s);
        await Sc.InsertCommitmentAsync(s, "room", room, T(10, 0), T(11, 20));
        await SqlHelpers.ExpectSqlStateAsync(
            () => Sc.InsertCommitmentAsync(s, "room", room, T(11, 0), T(12, 20)), Overlap, Constraint);
    }

    [Fact]
    public async Task TC43_two_overlapping_teacher_commitments_are_refused()
    {
        await using var s = await OwnerWithLockAsync();
        var teacher = await Sc.NewTeacherAsync(s);
        await Sc.InsertCommitmentAsync(s, "teacher", teacher, T(10, 0), T(11, 20));
        await SqlHelpers.ExpectSqlStateAsync(
            () => Sc.InsertCommitmentAsync(s, "teacher", teacher, T(10, 30), T(11, 0)), Overlap, Constraint);
    }

    [Fact]
    public async Task TC43_two_overlapping_leaf_group_commitments_are_refused()
    {
        await using var s = await OwnerWithLockAsync();
        var group = await Sc.NewLeafGroupAsync(s);
        await Sc.InsertCommitmentAsync(s, "group", group, T(10, 0), T(11, 20));
        await SqlHelpers.ExpectSqlStateAsync(
            () => Sc.InsertCommitmentAsync(s, "group", group, T(9, 0), T(10, 1)), Overlap, Constraint);
    }

    [Fact]
    public async Task TC43_adjacent_half_open_intervals_are_accepted()
    {
        await using var s = await OwnerWithLockAsync();
        var room = await Sc.NewRoomAsync(s);
        await Sc.InsertCommitmentAsync(s, "room", room, T(10, 0), T(11, 20));
        await Sc.InsertCommitmentAsync(s, "room", room, T(11, 20), T(12, 40));
    }

    [Fact]
    public async Task TC43_a_cancelled_row_does_not_block_an_overlapping_one()
    {
        await using var s = await OwnerWithLockAsync();
        var room = await Sc.NewRoomAsync(s);
        await Sc.InsertCommitmentAsync(s, "room", room, T(10, 0), T(11, 20), status: "cancelled");
        await Sc.InsertCommitmentAsync(s, "room", room, T(10, 30), T(11, 0));
    }

    [Fact]
    public async Task TC43_a_held_row_blocks_a_confirmed_overlap()
    {
        await using var s = await OwnerWithLockAsync();
        var room = await Sc.NewRoomAsync(s);
        await Sc.InsertCommitmentAsync(s, "room", room, T(10, 0), T(11, 20), status: "held");
        await SqlHelpers.ExpectSqlStateAsync(
            () => Sc.InsertCommitmentAsync(s, "room", room, T(10, 30), T(11, 0)), Overlap, Constraint);
    }

    [Fact]
    public async Task TC43_a_held_row_blocks_a_held_overlap()
    {
        await using var s = await OwnerWithLockAsync();
        var room = await Sc.NewRoomAsync(s);
        await Sc.InsertCommitmentAsync(s, "room", room, T(10, 0), T(11, 20), status: "held");
        await SqlHelpers.ExpectSqlStateAsync(
            () => Sc.InsertCommitmentAsync(s, "room", room, T(10, 30), T(11, 0), status: "held"), Overlap, Constraint);
    }

    [Fact]
    public async Task TC43_different_resources_with_the_same_interval_are_accepted()
    {
        await using var s = await OwnerWithLockAsync();
        var room = await Sc.NewRoomAsync(s);
        var teacher = await Sc.NewTeacherAsync(s);
        var group = await Sc.NewLeafGroupAsync(s);
        await Sc.InsertCommitmentAsync(s, "room", room, T(10, 0), T(11, 20));
        await Sc.InsertCommitmentAsync(s, "teacher", teacher, T(10, 0), T(11, 20));
        await Sc.InsertCommitmentAsync(s, "group", group, T(10, 0), T(11, 20));
    }

    [Fact]
    public async Task TC43_two_concurrent_transactions_on_the_same_slot_have_exactly_one_winner()
    {
        // Lock triggers are disabled on a private clone: with the semester lock the second writer would wait on it,
        // and this test is about the constraint alone.
        await using var clone = await ScratchClone.CreateAsync(fixture.Postgres, nameof(TC43_two_concurrent_transactions_on_the_same_slot_have_exactly_one_winner), disableLockTriggers: true);
        var data = clone.Data;
        await using var first = await Session.BeginAsync(clone.Database, DatabaseRoles.Migrator);
        await using var second = await Session.BeginAsync(clone.Database, DatabaseRoles.Migrator);

        await data.InsertCommitmentAsync(first, "room", data.Room2, T(10, 0), T(11, 20));
        var secondInsert = data.InsertCommitmentAsync(second, "room", data.Room2, T(10, 0), T(11, 20));

        // The second insert waits for the first transaction's outcome on the conflicting index entry.
        await Task.Delay(500, TestContext.Current.CancellationToken);
        secondInsert.IsCompleted.Should().BeFalse("the exclusion constraint waits for the first transaction to finish");

        await first.CommitAsync();
        var failure = await Assert.ThrowsAnyAsync<PostgresException>(() => secondInsert);
        failure.SqlState.Should().Be(Overlap);
        failure.ConstraintName.Should().Be(Constraint);

        await using var check = await Session.BeginAsync(clone.Database, DatabaseRoles.Migrator);
        (await check.ScalarAsync<long>("SELECT count(*) FROM commitment WHERE room_id = $1", data.Room2)).Should().Be(1);
    }
}
