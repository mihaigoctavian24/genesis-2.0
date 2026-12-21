using Genesis.Api.Infrastructure.Persistence;
using Genesis.Database.Tests.Infrastructure;
using Npgsql;

namespace Genesis.Database.Tests.Persistence;

/// <summary>
/// The unit of work against the real schema as <c>genesis_api</c> (D-20, D-21, SRS-INT-SW-04, SRS-NFR-SEC-04): the RLS context is
/// visible inside the scope, the ledger scope takes the semester lock first, nothing leaks onto a pooled connection, and
/// without a context sensitive writes are refused.
/// </summary>
public sealed class UnitOfWorkTests(ScenarioFixture fixture) : IClassFixture<ScenarioFixture>
{
    private const string InsertPlacement =
        "INSERT INTO genesis.placement (version_id, meeting_series_id, faculty_id, day_of_week, start_time, duration_minutes, room_id, week_mask, placed_by) " +
        "VALUES ($1, $2, $3, 1, '08:00', 80, $4, 3, 'manual')";

    private const string InsertCommitment =
        "INSERT INTO genesis.commitment (id, resource_kind, room_id, during, status, source_kind, booking_id, semester_id, faculty_id) " +
        "VALUES ($1, 'room', $2, tstzrange($3, $4, '[)'), 'confirmed', 'event', $5, $6, $7)";

    private const string HoldsSemesterLock =
        "SELECT count(*) FROM pg_locks WHERE locktype = 'advisory' AND pid = pg_backend_pid() AND granted AND objsubid = 1 " +
        "AND classid = ((hashtext('publish:' || $1::text)::bigint >> 32) & 4294967295)::oid " +
        "AND objid = (hashtext('publish:' || $1::text)::bigint & 4294967295)::oid";

    private Scenario Sc => fixture.Data;

    private NpgsqlDataSource ApiDataSource(int maxPoolSize = 20) =>
        new NpgsqlDataSourceBuilder(new NpgsqlConnectionStringBuilder(fixture.Database.ConnectionString(DatabaseRoles.Api)) { MaxPoolSize = maxPoolSize }.ConnectionString).Build();

    // One physical connection that Npgsql hands back as is: without NoResetOnClose it would run DISCARD ALL (or RESET ALL
    // and pg_advisory_unlock_all) on reuse and wipe session state however it was set, so only transaction scoping
    // (is_local = true, pg_advisory_xact_lock) can leave the reused connection clean.
    private NpgsqlDataSource UnresetPooledDataSource() =>
        new NpgsqlDataSourceBuilder(new NpgsqlConnectionStringBuilder(fixture.Database.ConnectionString(DatabaseRoles.Api))
        {
            MaxPoolSize = 1,
            NoResetOnClose = true,
        }.ConnectionString).Build();

    private static UnitOfWork Uow(NpgsqlDataSource dataSource) => new(dataSource, []);

    private static async Task<T> ScalarAsync<T>(NpgsqlConnection connection, NpgsqlTransaction? transaction, string sql, params object?[] args)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        foreach (var arg in args)
        {
            command.Parameters.Add(new NpgsqlParameter { Value = arg ?? DBNull.Value });
        }

        var value = await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);
        return value is null or DBNull ? default! : (T)value;
    }

    private static async Task ExecAsync(IUnitOfWorkScope scope, string sql, params object?[] args)
    {
        await using var command = new NpgsqlCommand(sql, scope.Connection, scope.Transaction);
        foreach (var arg in args)
        {
            command.Parameters.Add(new NpgsqlParameter { Value = arg ?? DBNull.Value });
        }

        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    private Task InsertCommitmentAsync(IUnitOfWorkScope scope, Guid faculty) =>
        ExecAsync(
            scope, InsertCommitment, Guid.CreateVersion7(), Sc.Room1, SqlHelpers.At(28, 8, 0), SqlHelpers.At(28, 9, 20), Sc.EventBooking, Sc.OpenSemester, faculty);

    [Fact]
    public async Task The_context_is_visible_inside_the_scope_and_the_connection_is_the_api_login()
    {
        await using var dataSource = ApiDataSource();
        var context = TestRlsContextProvider.ForFaculties(Sc.User1, Sc.F1, Sc.F2) with { Roles = ["dean_office", "a\"b\\c"], ProposalId = Guid.CreateVersion7(), RunId = Guid.CreateVersion7() };

        await using var scope = await Uow(dataSource).BeginAsync(context, ct: TestContext.Current.CancellationToken);

        (await ScalarAsync<string>(scope.Connection, scope.Transaction, "SELECT current_user")).Should().Be(DatabaseRoles.Api);
        (await ScalarAsync<string>(scope.Connection, scope.Transaction, "SELECT session_user")).Should().Be(DatabaseRoles.Api);
        (await ScalarAsync<string>(scope.Connection, scope.Transaction, "SELECT current_setting('genesis.user_id', true)")).Should().Be(Sc.User1.ToString());
        (await ScalarAsync<string>(scope.Connection, scope.Transaction, "SELECT current_setting('genesis.faculty_ids', true)")).Should().Be($"{{{Sc.F1},{Sc.F2}}}");
        (await ScalarAsync<string>(scope.Connection, scope.Transaction, "SELECT current_setting('genesis.context', true)")).Should().Be("api");
        (await ScalarAsync<string>(scope.Connection, scope.Transaction, "SELECT current_setting('genesis.proposal_id', true)")).Should().Be(context.ProposalId.ToString());
        (await ScalarAsync<string>(scope.Connection, scope.Transaction, "SELECT current_setting('genesis.run_id', true)")).Should().Be(context.RunId.ToString());
        (await ScalarAsync<bool>(scope.Connection, scope.Transaction, "SELECT 'a\"b\\c' = ANY (current_setting('genesis.roles', true)::text[])")).Should().BeTrue();
        (await ScalarAsync<int>(scope.Connection, scope.Transaction, "SELECT cardinality(genesis.ctx_faculty_ids())")).Should().Be(2);
    }

    [Fact]
    public async Task A_scope_without_a_ledger_semester_holds_no_advisory_lock()
    {
        await using var dataSource = ApiDataSource();
        await using var scope = await Uow(dataSource).BeginAsync(TestRlsContextProvider.ForFaculties(Sc.User1, Sc.F1), ct: TestContext.Current.CancellationToken);

        (await ScalarAsync<long>(scope.Connection, scope.Transaction, HoldsSemesterLock, Sc.OpenSemester)).Should().Be(0);
    }

    [Fact]
    public async Task A_ledger_scope_holds_the_semester_lock_and_may_write_a_commitment()
    {
        await using var dataSource = ApiDataSource();
        await using var scope = await Uow(dataSource).BeginLedgerAsync(
            Sc.OpenSemester, TestRlsContextProvider.ForFaculties(Sc.User1, Sc.F1), TestContext.Current.CancellationToken);

        (await ScalarAsync<long>(scope.Connection, scope.Transaction, HoldsSemesterLock, Sc.OpenSemester)).Should().Be(1);
        await InsertCommitmentAsync(scope, Sc.F1);
        (await ScalarAsync<long>(scope.Connection, scope.Transaction, "SELECT count(*) FROM genesis.commitment WHERE booking_id = $1 AND semester_id = $2", Sc.EventBooking, Sc.OpenSemester))
            .Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task A_scope_without_the_ledger_semester_is_refused_a_commitment_write_with_GN001()
    {
        await using var dataSource = ApiDataSource();
        await using var scope = await Uow(dataSource).BeginAsync(TestRlsContextProvider.ForFaculties(Sc.User1, Sc.F1), ct: TestContext.Current.CancellationToken);

        var error = await Assert.ThrowsAnyAsync<PostgresException>(() => InsertCommitmentAsync(scope, Sc.F1));
        error.SqlState.Should().Be("GN001");
    }

    [Fact]
    public async Task The_semester_lock_is_taken_while_the_scope_is_opened_so_a_second_ledger_scope_waits()
    {
        await using var dataSource = ApiDataSource();
        var uow = Uow(dataSource);
        var context = TestRlsContextProvider.ForFaculties(Sc.User1, Sc.F1);
        var first = await uow.BeginLedgerAsync(Sc.OpenSemester, context, TestContext.Current.CancellationToken);

        var secondOpening = uow.BeginLedgerAsync(Sc.OpenSemester, context, TestContext.Current.CancellationToken);
        await Task.Delay(750, TestContext.Current.CancellationToken);
        secondOpening.IsCompleted.Should().BeFalse(because: "the first scope still holds the semester lock");

        await first.DisposeAsync();
        await using var second = await secondOpening.WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
        (await ScalarAsync<long>(second.Connection, second.Transaction, HoldsSemesterLock, Sc.OpenSemester)).Should().Be(1);
    }

    [Fact]
    public async Task A_reused_pooled_connection_carries_neither_context_nor_lock_after_commit()
    {
        await using var dataSource = UnresetPooledDataSource();
        int firstPid;
        await using (var scope = await Uow(dataSource).BeginLedgerAsync(
                         Sc.OpenSemester, TestRlsContextProvider.ForFaculties(Sc.User1, Sc.F1), TestContext.Current.CancellationToken))
        {
            firstPid = await ScalarAsync<int>(scope.Connection, scope.Transaction, "SELECT pg_backend_pid()");
            (await ScalarAsync<long>(scope.Connection, scope.Transaction, HoldsSemesterLock, Sc.OpenSemester)).Should().Be(1);
            await scope.CommitAsync(TestContext.Current.CancellationToken);
        }

        await using var plain = await dataSource.OpenConnectionAsync(TestContext.Current.CancellationToken);
        (await ScalarAsync<int>(plain, null, "SELECT pg_backend_pid()")).Should().Be(firstPid, because: "the pool holds one connection");
        (await ScalarAsync<string>(plain, null, "SELECT COALESCE(current_setting('genesis.faculty_ids', true), '')")).Should().BeEmpty();
        (await ScalarAsync<string>(plain, null, "SELECT COALESCE(current_setting('genesis.user_id', true), '')")).Should().BeEmpty();
        (await ScalarAsync<string>(plain, null, "SELECT COALESCE(current_setting('genesis.roles', true), '')")).Should().BeEmpty();
        (await ScalarAsync<long>(plain, null, "SELECT count(*) FROM pg_locks WHERE locktype = 'advisory' AND pid = pg_backend_pid()")).Should().Be(0);
    }

    [Fact]
    public async Task A_rolled_back_scope_leaves_no_context_on_the_pooled_connection()
    {
        await using var dataSource = UnresetPooledDataSource();
        await using (var scope = await Uow(dataSource).BeginAsync(TestRlsContextProvider.ForFaculties(Sc.User1, Sc.F1), ct: TestContext.Current.CancellationToken))
        {
            (await ScalarAsync<string>(scope.Connection, scope.Transaction, "SELECT current_setting('genesis.faculty_ids', true)")).Should().NotBeEmpty();
        }

        await using var plain = await dataSource.OpenConnectionAsync(TestContext.Current.CancellationToken);
        (await ScalarAsync<string>(plain, null, "SELECT COALESCE(current_setting('genesis.faculty_ids', true), '')")).Should().BeEmpty();
    }

    [Fact]
    public async Task Negative_control_session_scoped_context_and_lock_survive_on_the_unreset_pooled_connection()
    {
        // Proves the two tests above can fail: what is set for the session, not the transaction, is still there on reuse.
        await using var dataSource = UnresetPooledDataSource();
        int firstPid;
        await using (var first = await dataSource.OpenConnectionAsync(TestContext.Current.CancellationToken))
        {
            await using var transaction = await first.BeginTransactionAsync(TestContext.Current.CancellationToken);
            firstPid = await ScalarAsync<int>(first, transaction, "SELECT pg_backend_pid()");
            await ScalarAsync<string>(first, transaction, "SELECT set_config('genesis.faculty_ids', $1, false)", $"{{{Sc.F1}}}");
            await ScalarAsync<object>(first, transaction, "SELECT pg_advisory_lock(7, 7)");
            await transaction.CommitAsync(TestContext.Current.CancellationToken);
        }

        await using var plain = await dataSource.OpenConnectionAsync(TestContext.Current.CancellationToken);
        (await ScalarAsync<int>(plain, null, "SELECT pg_backend_pid()")).Should().Be(firstPid, because: "the pool holds one connection");
        (await ScalarAsync<string>(plain, null, "SELECT COALESCE(current_setting('genesis.faculty_ids', true), '')")).Should().Be($"{{{Sc.F1}}}");
        (await ScalarAsync<long>(plain, null, "SELECT count(*) FROM pg_locks WHERE locktype = 'advisory' AND pid = pg_backend_pid()")).Should().Be(1);
        await ScalarAsync<object>(plain, null, "SELECT pg_advisory_unlock_all()");
    }

    [Fact]
    public async Task Without_a_context_a_sensitive_write_is_refused_by_row_level_security()
    {
        await using var dataSource = ApiDataSource();
        await using var scope = await Uow(dataSource).BeginAsync(RlsContext.Empty, ct: TestContext.Current.CancellationToken);

        var error = await Assert.ThrowsAnyAsync<PostgresException>(() => ExecAsync(scope, InsertPlacement, Sc.Version1, Sc.Series1, Sc.F1, Sc.Room1));
        error.SqlState.Should().Be("42501", because: "an empty context fails closed");
    }

    [Fact]
    public async Task With_the_faculty_in_the_context_the_same_sensitive_write_succeeds()
    {
        await using var dataSource = ApiDataSource();
        await using var scope = await Uow(dataSource).BeginAsync(TestRlsContextProvider.ForFaculties(Sc.User1, Sc.F1), ct: TestContext.Current.CancellationToken);

        await ExecAsync(scope, InsertPlacement, Sc.Version1, Sc.Series1, Sc.F1, Sc.Room1);
    }

    [Fact]
    public async Task Every_scope_bounds_its_lock_waits_with_a_transaction_scoped_lock_timeout()
    {
        await using var dataSource = ApiDataSource();
        await using var scope = await Uow(dataSource).BeginAsync(TestRlsContextProvider.ForFaculties(Sc.User1, Sc.F1), ct: TestContext.Current.CancellationToken);

        (await ScalarAsync<string>(scope.Connection, scope.Transaction, "SELECT current_setting('lock_timeout')")).Should().Be("10s");
        await scope.CommitAsync(TestContext.Current.CancellationToken);
        (await ScalarAsync<string>(scope.Connection, null, "SELECT current_setting('lock_timeout')")).Should().NotBe("10s", because: "the setting ends with the transaction");
    }
}
