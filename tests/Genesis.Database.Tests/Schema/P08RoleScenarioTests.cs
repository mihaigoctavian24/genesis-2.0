using Genesis.Database.Tests.Infrastructure;
using Npgsql;

namespace Genesis.Database.Tests.Schema;

/// <summary>
/// Group B of the design's validation table: which role may do what. Row-level-security mechanics, privileges,
/// default privileges, administrative schema creation and pg_dump, each as the role the row names.
/// </summary>
public sealed class P08RoleScenarioTests(ScenarioFixture fixture) : IClassFixture<ScenarioFixture>
{
    private const string InsertPlacement =
        "INSERT INTO placement (version_id, meeting_series_id, faculty_id, day_of_week, start_time, duration_minutes, room_id, week_mask, placed_by) " +
        "VALUES ($1, $2, $3, 1, '08:00', 80, $4, $5, $6)";

    private Scenario Sc => fixture.Data;

    private Task<Session> Owner() => fixture.BeginAsync(DatabaseRoles.Migrator);

    /// <summary>A committed draft version of faculty one with a placement for each of the two series.</summary>
    private async Task<Guid> DraftVersionWithTwoPlacementsAsync(int versionNo)
    {
        var version = Guid.CreateVersion7();
        await using var s = await Owner();
        await s.ExecAsync(
            "INSERT INTO timetable_version (id, timetable_id, faculty_id, version_no, status) VALUES ($1, $2, $3, $4, 'draft')",
            version, Sc.Timetable1, Sc.F1, versionNo);
        await s.ExecAsync(InsertPlacement, version, Sc.Series1, Sc.F1, Sc.Room1, 3L, "manual");
        await s.ExecAsync(InsertPlacement, version, Sc.Series2, Sc.F1, Sc.Room2, 3L, "manual");
        await s.CommitAsync();
        return version;
    }

    // ---- placements under row-level security ------------------------------------------------------------------

    [Fact]
    public async Task Api_updating_placements_of_faculty_one_with_the_context_of_faculty_two_changes_nothing_and_inserting_is_refused()
    {
        var version = await DraftVersionWithTwoPlacementsAsync(81);
        await using var s = await fixture.BeginAsync(DatabaseRoles.Api);
        await s.SetContextAsync(Sc.User2, [Sc.F2]);
        (await s.ExecAsync("UPDATE placement SET start_time = '09:00' WHERE version_id = $1", version)).Should().Be(0);
        await s.ExpectErrorAsync("42501", null, InsertPlacement, Sc.Version1, Sc.Series1, Sc.F1, Sc.Room1, 3L, "manual");
    }

    [Fact]
    public async Task Api_updates_and_deletes_its_own_placements_and_the_plans_show_the_context_evaluated_once_on_delete()
    {
        var version = await DraftVersionWithTwoPlacementsAsync(82);
        await using var s = await fixture.BeginAsync(DatabaseRoles.Api);
        await s.SetContextAsync(Sc.User1, [Sc.F1]);

        var updatePlan = string.Join('\n', (await s.RowsAsync($"EXPLAIN (VERBOSE, COSTS OFF) UPDATE placement SET start_time = '09:00' WHERE version_id = '{version}'")).Select(r => r[0]));
        var deletePlan = string.Join('\n', (await s.RowsAsync($"EXPLAIN (VERBOSE, COSTS OFF) DELETE FROM placement WHERE version_id = '{version}'")).Select(r => r[0]));
        updatePlan.Should().Contain("ctx_allows_series");
        deletePlan.Should().Contain("InitPlan");

        (await s.ExecAsync("UPDATE placement SET start_time = '09:00' WHERE version_id = $1", version)).Should().Be(2);
        (await s.ExecAsync("DELETE FROM placement WHERE version_id = $1", version)).Should().Be(2);
    }

    [Fact]
    public async Task Api_deleting_a_draft_version_with_two_placements_cascades_to_the_placements()
    {
        var version = await DraftVersionWithTwoPlacementsAsync(83);
        await using var s = await fixture.BeginAsync(DatabaseRoles.Api);
        await s.SetContextAsync(Sc.User1, [Sc.F1]);
        (await s.ExecAsync("DELETE FROM timetable_version WHERE id = $1", version)).Should().Be(1);
        (await s.ScalarAsync<long>("SELECT count(*) FROM placement WHERE version_id = $1", version)).Should().Be(0);
    }

    [Fact]
    public async Task General_secretariat_updates_another_facultys_version_and_writes_a_commitment_without_a_faculty()
    {
        await using var s = await fixture.BeginAsync(DatabaseRoles.Api);
        await s.SetContextAsync(Sc.User1, [Sc.F1], ["general_secretariat"]);
        (await s.ExecAsync("UPDATE timetable_version SET label = 'reviewed' WHERE id = $1", Sc.VersionF2)).Should().Be(1);

        await s.LockAsync(Sc.OpenSemester);
        const string insert =
            "INSERT INTO commitment (id, resource_kind, room_id, during, status, source_kind, booking_id, semester_id) " +
            "VALUES ($1, 'room', $2, tstzrange($3, $4, '[)'), 'confirmed', 'event', $5, $6)";
        (await s.ExecAsync(insert, Guid.CreateVersion7(), Sc.Room2, SqlHelpers.At(18, 10, 0), SqlHelpers.At(18, 11, 20), Sc.EventBooking, Sc.OpenSemester)).Should().Be(1);
    }

    [Fact]
    public async Task A_faculty_secretariat_context_cannot_update_another_facultys_version_or_write_a_commitment_without_a_faculty()
    {
        await using var s = await fixture.BeginAsync(DatabaseRoles.Api);
        await s.SetContextAsync(Sc.User1, [Sc.F1], ["faculty_secretariat"]);
        (await s.ExecAsync("UPDATE timetable_version SET label = 'reviewed' WHERE id = $1", Sc.VersionF2)).Should().Be(0);

        await s.LockAsync(Sc.OpenSemester);
        await s.ExpectErrorAsync(
            "42501", null,
            "INSERT INTO commitment (id, resource_kind, room_id, during, status, source_kind, booking_id, semester_id) " +
            "VALUES ($1, 'room', $2, tstzrange($3, $4, '[)'), 'confirmed', 'event', $5, $6)",
            Guid.CreateVersion7(), Sc.Room2, SqlHelpers.At(18, 10, 0), SqlHelpers.At(18, 11, 20), Sc.EventBooking, Sc.OpenSemester);
    }

    // ---- COPY, departments --------------------------------------------------------------------------------------

    [Fact]
    public async Task Copy_from_into_commitment_is_refused_for_the_api_under_row_level_security()
    {
        await using var s = await fixture.BeginAsync(DatabaseRoles.Api);
        var exception = await SqlHelpers.ExpectSqlStateAsync(
            async () =>
            {
                await using var writer = await s.Connection.BeginTextImportAsync("COPY genesis.commitment (id) FROM STDIN");
            },
            "0A000");
        exception.Message.Should().Contain("COPY FROM not supported with row-level security");
    }

    [Fact]
    public async Task Copy_from_into_placement_is_refused_for_the_worker_under_row_level_security()
    {
        await using var s = await fixture.BeginAsync(DatabaseRoles.Worker);
        var exception = await SqlHelpers.ExpectSqlStateAsync(
            async () =>
            {
                await using var writer = await s.Connection.BeginTextImportAsync("COPY genesis.placement (version_id) FROM STDIN");
            },
            "0A000");
        exception.Message.Should().Contain("COPY FROM not supported with row-level security");
    }

    [Fact]
    public async Task Api_reads_and_changes_departments_and_the_worker_cannot_read_them()
    {
        var department = Guid.CreateVersion7();
        await using (var api = await fixture.BeginAsync(DatabaseRoles.Api))
        {
            await api.ExecAsync("INSERT INTO department (id, code, name) VALUES ($1, 'APIDEP', 'Department')", department);
            (await api.ScalarAsync<long>("SELECT count(*) FROM department WHERE id = $1", department)).Should().Be(1);
            (await api.ExecAsync("UPDATE department SET name = 'Renamed' WHERE id = $1", department)).Should().Be(1);
            (await api.ExecAsync("DELETE FROM department WHERE id = $1", department)).Should().Be(1);
        }

        await using var worker = await fixture.BeginAsync(DatabaseRoles.Worker);
        await worker.ExpectErrorAsync("42501", null, "SELECT count(*) FROM department");
    }

    // ---- the worker ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task Worker_claims_its_run_from_the_context_once_and_cannot_touch_another_run()
    {
        await using var s = await fixture.BeginAsync(DatabaseRoles.Worker);
        await s.SetContextAsync(context: "run", runId: Sc.Run1);
        const string claim =
            "UPDATE generation_run SET status = 'running', attempt = attempt + 1, started_at = now(), heartbeat_at = now() " +
            "WHERE id = $1 AND status = 'queued' AND attempt < 4";
        (await s.ExecAsync(claim, Sc.Run1)).Should().Be(1);
        (await s.ExecAsync(claim, Sc.Run1)).Should().Be(0);
        (await s.ExecAsync(claim, Sc.Run2)).Should().Be(0);
    }

    [Fact]
    public async Task Worker_allocates_the_next_version_number_although_it_sees_no_versions_and_inserts_a_version_with_placements()
    {
        await using (var setup = await Owner())
        {
            await setup.ExecAsync(
                "INSERT INTO timetable_version (id, timetable_id, faculty_id, version_no, status) VALUES ($1, $2, $3, 4, 'draft')",
                Guid.CreateVersion7(), Sc.Timetable2, Sc.F2);
            await setup.CommitAsync();
        }

        await using var s = await fixture.BeginAsync(DatabaseRoles.Worker);
        await s.SetContextAsync(context: "run", runId: Sc.Run2);
        (await s.ScalarAsync<long>("SELECT count(*) FROM timetable_version")).Should().Be(0);
        var number = await s.ScalarAsync<int>("SELECT allocate_version_no($1)", Sc.Timetable2);
        number.Should().Be(5);

        var version = Guid.CreateVersion7();
        await s.ExecAsync(
            "INSERT INTO timetable_version (id, timetable_id, faculty_id, version_no, status, source_run_id) VALUES ($1, $2, $3, $4, 'draft', $5)",
            version, Sc.Timetable2, Sc.F2, number, Sc.Run2);
        (await s.ExecAsync(
            "INSERT INTO placement (version_id, meeting_series_id, faculty_id, day_of_week, start_time, duration_minutes, room_id, week_mask, placed_by) " +
            "SELECT $1, x, $2, 1, '08:00', 80, $3, 3, 'ga' FROM unnest($4::uuid[]) AS x",
            version, Sc.F2, Sc.Room1, new[] { Sc.Series1, Sc.Series2 })).Should().Be(2);
    }

    [Fact]
    public async Task Worker_placement_outside_the_period_is_refused_by_the_guard_and_returning_xmin_is_denied()
    {
        await using var s = await fixture.BeginAsync(DatabaseRoles.Worker);
        await s.SetContextAsync(context: "run", runId: Sc.Run1);
        var version = Guid.CreateVersion7();
        await s.ExecAsync(
            "INSERT INTO timetable_version (id, timetable_id, faculty_id, version_no, status, source_run_id) VALUES ($1, $2, $3, 70, 'draft', $4)",
            version, Sc.Timetable1, Sc.F1, Sc.Run1);
        await s.ExpectErrorAsync("23514", "placement_mask_in_period", InsertPlacement, version, Sc.Series1, Sc.F1, Sc.Room1, 1L << 10, "ga");
        await s.ExpectErrorAsync("42501", null, InsertPlacement + " RETURNING xmin", version, Sc.Series1, Sc.F1, Sc.Room1, 3L, "ga");
    }

    [Fact]
    public async Task Worker_cannot_write_a_placement_for_a_version_of_another_run()
    {
        await using var s = await fixture.BeginAsync(DatabaseRoles.Worker);
        await s.SetContextAsync(context: "run", runId: Sc.Run1);
        await s.ExpectErrorAsync("42501", null, InsertPlacement, Sc.Version1, Sc.Series1, Sc.F1, Sc.Room1, 3L, "ga");
    }

    // ---- audit, hangfire, supabase roles -----------------------------------------------------------------------

    [Fact]
    public async Task Api_cannot_update_the_audit_log()
    {
        await using var s = await fixture.BeginAsync(DatabaseRoles.Api);
        await s.ExpectErrorAsync("42501", null, "UPDATE audit_event SET action = 'x'");
        await s.ExpectErrorAsync("42501", null, "DELETE FROM audit_event");
    }

    [Fact]
    public async Task A_table_created_by_the_migrator_in_hangfire_is_writable_by_the_api_through_default_privileges()
    {
        await using var owner = await Owner();
        var table = "hf_" + Guid.NewGuid().ToString("N")[..10];
        await owner.ExecAsync($"CREATE TABLE hangfire.{table} (id int PRIMARY KEY)");
        await owner.CommitAsync();
        try
        {
            await using var api = await fixture.BeginAsync(DatabaseRoles.Api);
            (await api.ExecAsync($"INSERT INTO hangfire.{table} (id) VALUES (1)")).Should().Be(1);
        }
        finally
        {
            await using var cleanup = await Owner();
            await cleanup.ExecAsync($"DROP TABLE hangfire.{table}");
            await cleanup.CommitAsync();
        }
    }

    [Fact]
    public async Task Anon_cannot_read_the_genesis_schema_or_push_subscriptions()
    {
        await using var connection = new NpgsqlConnection(fixture.Postgres.SuperuserConnectionString(fixture.Database.Name));
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using (var setRole = new NpgsqlCommand("SET ROLE anon", connection))
        {
            await setRole.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        var read = await SqlHelpers.ExpectSqlStateAsync(
            async () =>
            {
                await using var command = new NpgsqlCommand("SELECT count(*) FROM genesis.faculty", connection);
                await command.ExecuteScalarAsync();
            },
            "42501");
        read.Message.Should().Contain("permission denied for schema genesis");

        await SqlHelpers.ExpectSqlStateAsync(
            async () =>
            {
                await using var command = new NpgsqlCommand("SELECT count(*) FROM genesis.push_subscription", connection);
                await command.ExecuteScalarAsync();
            },
            "42501");
    }

    // ---- administrative role, dump, FORCE -----------------------------------------------------------------------

    [Fact]
    public async Task The_admin_role_without_superuser_creates_a_schema_for_another_role_only_after_granting_it_to_itself()
    {
        await using var s = await fixture.BeginAsync(DatabaseRoles.Admin);
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var role = "scratch_owner_" + suffix;
        await s.ExecAsync($"CREATE ROLE {role} NOLOGIN");
        var refusal = await Assert.ThrowsAnyAsync<PostgresException>(async () => await s.ExecAsync($"SAVEPOINT a; CREATE SCHEMA scratch_{suffix} AUTHORIZATION {role}"));
        refusal.SqlState.Should().Be("42501");
        refusal.Message.Should().Contain("must be able to SET ROLE");
        await s.ExecAsync("ROLLBACK TO SAVEPOINT a");
        await s.ExecAsync($"GRANT {role} TO CURRENT_USER");
        await s.ExecAsync($"CREATE SCHEMA scratch_{suffix} AUTHORIZATION {role}");
    }

    [Fact]
    public async Task Pg_dump_fails_as_the_api_under_row_level_security_and_succeeds_as_the_migrator_with_all_62_tables()
    {
        async Task<(long ExitCode, string Stdout, string Stderr)> Dump(string role) =>
            await fixture.Postgres.ExecInContainerAsync(
                "env", "PGPASSWORD=" + fixture.Postgres.PasswordFor(role), "pg_dump", "-h", "127.0.0.1", "-U", role,
                "-d", fixture.Database.Name, "--schema=genesis", "--schema=hangfire");

        var asApi = await Dump(DatabaseRoles.Api);
        asApi.ExitCode.Should().NotBe(0);
        asApi.Stderr.Should().Contain("row-level security");

        var asMigrator = await Dump(DatabaseRoles.Migrator);
        asMigrator.ExitCode.Should().Be(0, asMigrator.Stderr);
        asMigrator.Stdout.Split('\n').Count(l => l.StartsWith("CREATE TABLE genesis.", StringComparison.Ordinal)).Should().Be(62);
        asMigrator.Stdout.Should().Contain("COPY genesis.institution");
    }

    [Fact]
    public async Task With_force_row_level_security_the_guards_fail_closed_and_nothing_is_accepted_silently()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture.Postgres, nameof(P08RoleScenarioTests));
        await clone.ExecuteAsOwnerAsync(
            """
            DO $$
            DECLARE t text;
            BEGIN
                FOR t IN SELECT tablename FROM pg_tables WHERE schemaname = 'genesis' LOOP
                    EXECUTE format('ALTER TABLE genesis.%I FORCE ROW LEVEL SECURITY', t);
                END LOOP;
            END $$
            """);
        var data = clone.Data;

        await using var s = await Session.BeginAsync(clone.Database, DatabaseRoles.Api);
        await s.SetContextAsync(data.User1, [data.F1]);
        await s.ExpectErrorAsync("23514", "placement_version_editable", InsertPlacement, data.Version1, data.Series1, data.F1, data.Room1, 255L, "manual");
        await s.ExpectErrorAsync("23503", null, "SELECT allocate_version_no($1)", data.Timetable1);
        await s.ExpectErrorAsync(
            "23514", "semester_archived",
            "INSERT INTO booking (id, semester_id, room_id, kind, title, pattern_kind, starts_at, ends_at, requested_by) " +
            "VALUES ($1, $2, $3, 'event', 't', 'single', now(), now() + interval '1 hour', $4)",
            Guid.CreateVersion7(), data.OpenSemester, data.Room1, data.User1);
        await s.LockAsync(data.OpenSemester);
        await s.ExpectErrorAsync(
            "23514", "commitment_leaf_group",
            "INSERT INTO commitment (id, resource_kind, group_id, during, status, source_kind, booking_id, semester_id, faculty_id) " +
            "VALUES ($1, 'group', $2, tstzrange($3, $4, '[)'), 'confirmed', 'event', $5, $6, $7)",
            Guid.CreateVersion7(), data.LeafGroup, SqlHelpers.At(19, 10, 0), SqlHelpers.At(19, 11, 20), data.EventBooking, data.OpenSemester, data.F1);
    }
}
