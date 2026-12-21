using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Registry;

public sealed class SemesterLockTests(ScenarioFixture fixture) : IClassFixture<ScenarioFixture>
{
    private const string LockState = "GN001";

    private Scenario Sc => fixture.Data;

    private static DateTime T(int hour, int minute) => SqlHelpers.At(13, hour, minute);

    [Fact]
    public async Task A_commitment_insert_without_the_semester_lock_is_refused_with_GN001()
    {
        await using var s = await fixture.BeginAsync(DatabaseRoles.Migrator);
        var room = await Sc.NewRoomAsync(s);
        await SqlHelpers.ExpectSqlStateAsync(
            () => Sc.InsertCommitmentAsync(s, "room", room, T(10, 0), T(11, 20)), LockState, "commitment_semester_lock");
    }

    [Fact]
    public async Task A_commitment_insert_with_another_semesters_lock_is_refused_with_GN001()
    {
        await using var s = await fixture.BeginAsync(DatabaseRoles.Migrator);
        var room = await Sc.NewRoomAsync(s);
        await s.LockAsync(Sc.ArchivedSemester);
        await SqlHelpers.ExpectSqlStateAsync(
            () => Sc.InsertCommitmentAsync(s, "room", room, T(10, 0), T(11, 20)), LockState, "commitment_semester_lock");
    }

    [Fact]
    public async Task A_commitment_insert_with_the_right_lock_is_accepted()
    {
        await using var s = await fixture.BeginAsync(DatabaseRoles.Migrator);
        var room = await Sc.NewRoomAsync(s);
        await s.LockAsync(Sc.OpenSemester);
        await Sc.InsertCommitmentAsync(s, "room", room, T(10, 0), T(11, 20));
    }

    [Fact]
    public async Task The_lock_is_visible_in_pg_locks_with_the_classid_objid_formula()
    {
        await using var s = await fixture.BeginAsync(DatabaseRoles.Migrator);
        await s.LockAsync(Sc.OpenSemester);
        var held = await s.ScalarAsync<long>(
            """
            SELECT count(*) FROM pg_locks l
             WHERE l.locktype = 'advisory' AND l.pid = pg_backend_pid() AND l.granted AND l.mode = 'ExclusiveLock'
               AND l.objsubid = 2 AND l.classid = $2::oid
               AND l.objid   = (hashtext('publish:' || $1::text)::bigint & 4294967295)::oid
            """,
            Sc.OpenSemester.ToString(), (long)SqlHelpers.SemesterLockNamespace);
        held.Should().Be(1);
    }

    [Fact]
    public async Task A_shared_lock_on_the_same_keys_is_refused_with_GN001()
    {
        // pg_advisory_xact_lock_shared takes the same keys in ShareLock mode, which concurrent writers could all hold (A-WR-01).
        await using var s = await fixture.BeginAsync(DatabaseRoles.Migrator);
        var room = await Sc.NewRoomAsync(s);
        await s.ExecAsync(
            "SELECT pg_advisory_xact_lock_shared($2, hashtext('publish:' || $1::text))",
            Sc.OpenSemester.ToString(), SqlHelpers.SemesterLockNamespace);
        await SqlHelpers.ExpectSqlStateAsync(
            () => Sc.InsertCommitmentAsync(s, "room", room, T(10, 0), T(11, 20)), LockState, "commitment_semester_lock");
    }

    [Fact]
    public async Task The_old_single_key_lock_is_refused_with_GN001()
    {
        // The bigint form lives in the shared single-key space (objsubid = 1); only the namespaced two-key form counts (B-IN-01).
        await using var s = await fixture.BeginAsync(DatabaseRoles.Migrator);
        var room = await Sc.NewRoomAsync(s);
        await s.ExecAsync("SELECT pg_advisory_xact_lock(hashtext('publish:' || $1::text))", Sc.OpenSemester.ToString());
        await SqlHelpers.ExpectSqlStateAsync(
            () => Sc.InsertCommitmentAsync(s, "room", room, T(10, 0), T(11, 20)), LockState, "commitment_semester_lock");
    }

    [Fact]
    public async Task A_two_key_lock_in_another_namespace_is_refused_with_GN001()
    {
        await using var s = await fixture.BeginAsync(DatabaseRoles.Migrator);
        var room = await Sc.NewRoomAsync(s);
        await s.ExecAsync("SELECT pg_advisory_xact_lock(1, hashtext('publish:' || $1::text))", Sc.OpenSemester.ToString());
        await SqlHelpers.ExpectSqlStateAsync(
            () => Sc.InsertCommitmentAsync(s, "room", room, T(10, 0), T(11, 20)), LockState, "commitment_semester_lock");
    }

    [Fact]
    public async Task A_forty_row_batch_spanning_two_semesters_with_one_lock_is_refused_with_GN001()
    {
        await using var s = await fixture.BeginAsync(DatabaseRoles.Migrator);
        var room = await Sc.NewRoomAsync(s);
        var second = Guid.CreateVersion7();
        await s.ExecAsync(
            "INSERT INTO semester (id, academic_year_id, number, start_date, end_date, status) " +
            "SELECT $1, academic_year_id, 1, '2026-10-01', '2027-02-15', 'teaching' FROM semester WHERE id = $2",
            second, Sc.OpenSemester);
        var secondBooking = Guid.CreateVersion7();
        await s.ExecAsync(
            "INSERT INTO booking (id, semester_id, room_id, kind, title, pattern_kind, starts_at, ends_at, status, requested_by) " +
            "VALUES ($1, $2, $3, 'event', 'Second semester event', 'single', '2027-01-20T10:00:00Z', '2027-01-20T12:00:00Z', 'confirmed', $4)",
            secondBooking, second, room, Sc.User1);
        await s.LockAsync(Sc.OpenSemester);

        // Each row carries the semester of its own booking, so only the lock decides the outcome.
        const string batch =
            """
            INSERT INTO commitment (id, resource_kind, room_id, during, status, source_kind, booking_id, semester_id)
            SELECT gen_random_uuid(), 'room', $1, tstzrange($2::timestamptz + n * interval '1 day', $2::timestamptz + n * interval '1 day' + interval '1 hour', '[)'),
                   'confirmed', 'event', CASE WHEN n % 2 = 0 THEN $3 ELSE $6 END, CASE WHEN n % 2 = 0 THEN $4 ELSE $5 END
              FROM generate_series(1, 40) AS n
            """;
        await s.ExpectErrorAsync(LockState, "commitment_semester_lock", batch, room, SqlHelpers.At(1, 8, 0), Sc.EventBooking, Sc.OpenSemester, second, secondBooking);

        await s.LockAsync(second);
        (await s.ExecAsync(batch, room, SqlHelpers.At(1, 8, 0), Sc.EventBooking, Sc.OpenSemester, second, secondBooking)).Should().Be(40);
    }

    [Fact]
    public async Task Update_and_delete_without_the_lock_are_refused_with_GN001()
    {
        var room = Guid.Empty;
        Guid commitment;
        await using (var setup = await fixture.BeginAsync(DatabaseRoles.Migrator))
        {
            room = await Sc.NewRoomAsync(setup);
            await setup.LockAsync(Sc.OpenSemester);
            commitment = await Sc.InsertCommitmentAsync(setup, "room", room, T(10, 0), T(11, 20));
            await setup.CommitAsync();
        }

        await using var s = await fixture.BeginAsync(DatabaseRoles.Migrator);
        await s.ExpectErrorAsync(LockState, "commitment_semester_lock", "UPDATE commitment SET title = 'x' WHERE id = $1", commitment);
        await s.ExpectErrorAsync(LockState, "commitment_semester_lock", "DELETE FROM commitment WHERE id = $1", commitment);

        await s.LockAsync(Sc.OpenSemester);
        (await s.ExecAsync("UPDATE commitment SET title = 'x' WHERE id = $1", commitment)).Should().Be(1);
        (await s.ExecAsync("DELETE FROM commitment WHERE id = $1", commitment)).Should().Be(1);
    }

    [Fact]
    public async Task Changing_the_semester_of_a_commitment_is_refused_even_with_the_lock()
    {
        await using var s = await fixture.BeginAsync(DatabaseRoles.Migrator);
        var room = await Sc.NewRoomAsync(s);
        await s.LockAsync(Sc.OpenSemester);
        var commitment = await Sc.InsertCommitmentAsync(s, "room", room, T(10, 0), T(11, 20));
        await s.ExpectErrorAsync(
            LockState, "commitment_semester_immutable",
            "UPDATE commitment SET semester_id = $2 WHERE id = $1", commitment, Sc.ArchivedSemester);
    }

    [Fact]
    public async Task Truncating_the_commitment_table_is_refused()
    {
        await using var s = await fixture.BeginAsync(DatabaseRoles.Migrator);
        await s.ExpectErrorAsync(LockState, "commitment_semester_lock", "TRUNCATE genesis.commitment CASCADE");
    }

    [Fact]
    public async Task The_api_role_is_bound_by_the_lock_as_well()
    {
        var room = Guid.Empty;
        await using (var setup = await fixture.BeginAsync(DatabaseRoles.Migrator))
        {
            room = await Sc.NewRoomAsync(setup);
            await setup.CommitAsync();
        }

        await using var s = await fixture.BeginAsync(DatabaseRoles.Api);
        await s.SetContextAsync(Sc.User1, [Sc.F1]);
        await SqlHelpers.ExpectSqlStateAsync(
            () => Sc.InsertCommitmentAsync(s, "room", room, T(10, 0), T(11, 20)), LockState, "commitment_semester_lock");
    }
}
