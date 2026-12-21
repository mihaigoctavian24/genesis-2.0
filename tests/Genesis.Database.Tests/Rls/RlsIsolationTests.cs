using Genesis.Database.Tests.Infrastructure;
using Npgsql;

namespace Genesis.Database.Tests.Rls;

/// <summary>
/// TC-74: row-level security as the second isolation barrier between faculties (SRS-NFR-SEC-04). The API role works
/// with one faculty's context: writes to another faculty's sensitive data are refused, an empty context refuses them
/// too (fail closed), a pooled connection keeps no context after commit, and the Supabase API roles see nothing.
/// </summary>
public sealed class RlsIsolationTests(ScenarioFixture fixture) : IClassFixture<ScenarioFixture>
{
    private const string InsertPlacement =
        "INSERT INTO placement (version_id, meeting_series_id, faculty_id, day_of_week, start_time, duration_minutes, room_id, week_mask, placed_by) " +
        "VALUES ($1, $2, $3, 1, '08:00', 80, $4, $5, $6)";

    private static readonly string[] DeanOffice = ["dean_office"];

    private Scenario Sc => fixture.Data;

    private Task<Session> Owner() => fixture.BeginAsync(DatabaseRoles.Migrator);

    /// <summary>A committed draft version of the faculty with one placement of the first series.</summary>
    private async Task<Guid> DraftVersionWithPlacementAsync(Guid timetable, Guid faculty, int versionNo)
    {
        var version = Guid.CreateVersion7();
        await using var s = await Owner();
        await s.ExecAsync(
            "INSERT INTO timetable_version (id, timetable_id, faculty_id, version_no, status) VALUES ($1, $2, $3, $4, 'draft')",
            version, timetable, faculty, versionNo);
        await s.ExecAsync(InsertPlacement, version, Sc.Series1, faculty, Sc.Room1, 3L, "manual");
        await s.CommitAsync();
        return version;
    }

    private async Task<Session> ApiAsync(Guid? faculty, IEnumerable<string>? roles = null)
    {
        var s = await fixture.BeginAsync(DatabaseRoles.Api);
        if (faculty is not null)
        {
            await s.SetContextAsync(Sc.User1, [faculty.Value], roles ?? DeanOffice);
        }

        return s;
    }

    [Fact]
    public async Task TC74_update_of_the_other_facultys_placements_affects_no_rows()
    {
        var version = await DraftVersionWithPlacementAsync(Sc.Timetable2, Sc.F2, 101);
        await using var s = await ApiAsync(Sc.F1);
        (await s.ExecAsync("UPDATE placement SET start_time = '09:00' WHERE version_id = $1", version)).Should().Be(0);
        (await s.ExecAsync("DELETE FROM placement WHERE version_id = $1", version)).Should().Be(0);
    }

    [Fact]
    public async Task TC74_insert_of_a_placement_of_the_other_faculty_is_refused_by_row_level_security()
    {
        var version = await DraftVersionWithPlacementAsync(Sc.Timetable2, Sc.F2, 102);
        await using var s = await ApiAsync(Sc.F1);
        var failure = await SqlHelpers.ExpectSqlStateAsync(
            () => s.ExecAsync(InsertPlacement, version, Sc.Series2, Sc.F2, Sc.Room2, 3L, "manual"), "42501");
        failure.Message.Should().Contain("row-level security");
    }

    [Fact]
    public async Task TC74_insert_of_a_commitment_of_the_other_faculty_is_refused_with_the_semester_lock_taken()
    {
        // A booking requested by F2, so the commitment's faculty matches its source and only row-level security refuses it.
        var bookingOfF2 = Guid.CreateVersion7();
        await using (var setup = await fixture.BeginAsync(DatabaseRoles.Migrator))
        {
            await setup.ExecAsync(
                "INSERT INTO booking (id, semester_id, room_id, kind, title, pattern_kind, starts_at, ends_at, status, requested_by, requesting_faculty_id) " +
                "VALUES ($1, $2, $3, 'event', 'F2 event', 'single', '2027-03-25T10:00:00Z', '2027-03-25T12:00:00Z', 'confirmed', $4, $5)",
                bookingOfF2, Sc.OpenSemester, Sc.Room2, Sc.User1, Sc.F2);
            await setup.CommitAsync();
        }

        await using var s = await ApiAsync(Sc.F1);
        await s.LockAsync(Sc.OpenSemester);
        var failure = await SqlHelpers.ExpectSqlStateAsync(
            () => Sc.InsertCommitmentAsync(s, "room", Sc.Room2, SqlHelpers.At(25, 10, 0), SqlHelpers.At(25, 11, 20), booking: bookingOfF2, faculty: Sc.F2), "42501");
        failure.Message.Should().Contain("row-level security");
    }

    [Fact]
    public async Task TC74_the_same_writes_for_the_own_faculty_succeed()
    {
        var version = await DraftVersionWithPlacementAsync(Sc.Timetable1, Sc.F1, 103);
        await using var s = await ApiAsync(Sc.F1);
        (await s.ExecAsync("UPDATE placement SET start_time = '09:00' WHERE version_id = $1", version)).Should().Be(1);
        (await s.ExecAsync("DELETE FROM placement WHERE version_id = $1", version)).Should().Be(1);
        (await s.ExecAsync(InsertPlacement, version, Sc.Series2, Sc.F1, Sc.Room2, 3L, "manual")).Should().Be(1);

        await s.LockAsync(Sc.OpenSemester);
        await Sc.InsertCommitmentAsync(s, "room", Sc.Room2, SqlHelpers.At(25, 10, 0), SqlHelpers.At(25, 11, 20), faculty: Sc.F1);
    }

    [Fact]
    public async Task TC74_without_a_context_sensitive_writes_of_any_faculty_are_refused_fail_closed()
    {
        var version = await DraftVersionWithPlacementAsync(Sc.Timetable1, Sc.F1, 104);
        await using var s = await ApiAsync(faculty: null);
        (await s.ExecAsync("UPDATE placement SET start_time = '09:00' WHERE version_id = $1", version)).Should().Be(0);
        await s.ExpectErrorAsync("42501", null, InsertPlacement, version, Sc.Series2, Sc.F1, Sc.Room2, 3L, "manual");

        await s.LockAsync(Sc.OpenSemester);
        await s.ExpectErrorAsync(
            "42501", null,
            "INSERT INTO commitment (id, resource_kind, room_id, during, status, source_kind, booking_id, semester_id, faculty_id) " +
            "VALUES ($1, 'room', $2, tstzrange($3, $4, '[)'), 'confirmed', 'event', $5, $6, $7)",
            Guid.CreateVersion7(), Sc.Room2, SqlHelpers.At(26, 10, 0), SqlHelpers.At(26, 11, 20), Sc.EventBooking, Sc.OpenSemester, Sc.F1);
    }

    [Fact]
    public async Task TC74_the_general_secretariat_writes_a_commitment_without_a_faculty()
    {
        await using var s = await ApiAsync(Sc.F1, ["general_secretariat"]);
        await s.LockAsync(Sc.OpenSemester);
        (await s.ExecAsync(
            "INSERT INTO commitment (id, resource_kind, room_id, during, status, source_kind, booking_id, semester_id) " +
            "VALUES ($1, 'room', $2, tstzrange($3, $4, '[)'), 'confirmed', 'event', $5, $6)",
            Guid.CreateVersion7(), Sc.Room2, SqlHelpers.At(27, 10, 0), SqlHelpers.At(27, 11, 20), Sc.EventBooking, Sc.OpenSemester)).Should().Be(1);
    }

    [Fact]
    public async Task TC74_a_pooled_connection_keeps_no_context_after_the_transaction_commits()
    {
        // A data source of its own with a single connection, so the second open must return the very connection the first used.
        // Test databases being dropped in parallel call ClearAllPools, which empties the pools of plain connection strings
        // but not those of an explicitly built data source. NoResetOnClose: Npgsql would otherwise reset the session on
        // reuse (DISCARD ALL) and hide a context set for the session; only the transaction scoping may clear it here.
        // UnitOfWorkTests holds the negative control that a session-scoped value does survive this pool.
        var pooled = new NpgsqlConnectionStringBuilder(fixture.Database.ConnectionString(DatabaseRoles.Api))
        {
            Pooling = true,
            MaxPoolSize = 1,
            NoResetOnClose = true,
            ApplicationName = "tc74_pooled_reuse",
        }.ConnectionString;
        await using var dataSource = NpgsqlDataSource.Create(pooled);
        int firstPid;
        await using (var first = await dataSource.OpenConnectionAsync(TestContext.Current.CancellationToken))
        {
            await using var transaction = await first.BeginTransactionAsync(TestContext.Current.CancellationToken);
            await SqlHelpers.SetContextAsync(first, transaction, Sc.User1, [Sc.F1], DeanOffice);
            await using (var inside = new NpgsqlCommand("SELECT current_setting('genesis.faculty_ids', true), pg_backend_pid()", first, transaction))
            await using (var reader = await inside.ExecuteReaderAsync(TestContext.Current.CancellationToken))
            {
                (await reader.ReadAsync(TestContext.Current.CancellationToken)).Should().BeTrue();
                reader.GetString(0).Should().Contain(Sc.F1.ToString());
                firstPid = reader.GetInt32(1);
            }

            await transaction.CommitAsync(TestContext.Current.CancellationToken);
        }

        await using var second = await dataSource.OpenConnectionAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(
            "SELECT pg_backend_pid(), current_setting('genesis.faculty_ids', true), current_setting('genesis.roles', true), current_setting('genesis.user_id', true), cardinality(genesis.ctx_faculty_ids())",
            second);
        await using var result = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        (await result.ReadAsync(TestContext.Current.CancellationToken)).Should().BeTrue();
        result.GetInt32(0).Should().Be(firstPid, because: "the same physical connection came back from the pool");
        (await result.IsDBNullAsync(1, TestContext.Current.CancellationToken) ? string.Empty : result.GetString(1)).Should().BeEmpty();
        (await result.IsDBNullAsync(2, TestContext.Current.CancellationToken) ? string.Empty : result.GetString(2)).Should().BeEmpty();
        (await result.IsDBNullAsync(3, TestContext.Current.CancellationToken) ? string.Empty : result.GetString(3)).Should().BeEmpty();
        result.GetInt32(4).Should().Be(0);
    }

    [Theory]
    [InlineData(DatabaseRoles.Anon)]
    [InlineData(DatabaseRoles.Authenticated)]
    public async Task TC74_the_supabase_api_roles_see_no_genesis_table(string role)
    {
        List<string> tables;
        await using (var owner = await fixture.Database.OpenAsync(DatabaseRoles.Migrator))
        await using (var list = new NpgsqlCommand(
                         "SELECT c.relname FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'genesis' AND c.relkind IN ('r', 'p') ORDER BY c.relname COLLATE \"C\"", owner))
        await using (var reader = await list.ExecuteReaderAsync(TestContext.Current.CancellationToken))
        {
            tables = [];
            while (await reader.ReadAsync(TestContext.Current.CancellationToken))
            {
                tables.Add(reader.GetString(0));
            }
        }

        tables.Should().HaveCount(62);
        await using var connection = new NpgsqlConnection(fixture.Postgres.SuperuserConnectionString(fixture.Database.Name));
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using (var setRole = new NpgsqlCommand($"SET ROLE {role}", connection))
        {
            await setRole.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        foreach (var table in tables)
        {
            var failure = await SqlHelpers.ExpectSqlStateAsync(
                async () =>
                {
                    await using var select = new NpgsqlCommand($"SELECT count(*) FROM genesis.\"{table}\"", connection);
                    await select.ExecuteScalarAsync();
                },
                "42501");
            failure.Message.Should().Contain("permission denied for schema genesis", because: table);
        }
    }
}
