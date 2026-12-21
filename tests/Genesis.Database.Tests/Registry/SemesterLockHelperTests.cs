using Genesis.Api.Infrastructure.Persistence;
using Genesis.Database.Tests.Infrastructure;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Genesis.Database.Tests.Registry;

/// <summary>SemesterLock (D-26, ADR-0014): one key formula shared by the ledger and by every other semester-scoped writer.</summary>
public sealed class SemesterLockHelperTests(ScenarioFixture fixture) : IClassFixture<ScenarioFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Scenario Sc => fixture.Data;

    private NpgsqlDataSource DataSource() => NpgsqlDataSource.Create(fixture.Database.ConnectionString(DatabaseRoles.Api));

    private static UnitOfWork Uow(NpgsqlDataSource dataSource, TimeSpan? lockTimeout = null) =>
        new(dataSource, [], lockTimeout is { } t ? Options.Create(new PersistenceOptions { LockTimeout = t }) : null);

    [Fact]
    public void The_key_is_publish_and_the_lower_case_id()
    {
        var id = Guid.Parse("0198A1B2-C3D4-7E5F-8A9B-0C1D2E3F4A5B");
        SemesterLock.Key(id).Should().Be("publish:0198a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b");
        SemesterLock.Namespace.Should().Be(SqlHelpers.SemesterLockNamespace);
    }

    [Fact]
    public async Task Acquire_holds_an_exclusive_advisory_lock_with_the_classid_objid_formula()
    {
        await using var dataSource = DataSource();
        await using var scope = await Uow(dataSource).BeginAsync(TestRlsContextProvider.System, Ct);
        await SemesterLock.AcquireAsync(scope, Sc.OpenSemester, Ct);

        await using var command = new NpgsqlCommand(
            """
            SELECT count(*) FROM pg_locks l
             WHERE l.locktype = 'advisory' AND l.pid = pg_backend_pid() AND l.granted AND l.mode = 'ExclusiveLock'
               AND l.objsubid = 2 AND l.classid = $2::oid
               AND l.objid   = (hashtext('publish:' || $1::text)::bigint & 4294967295)::oid
            """,
            scope.Connection,
            scope.Transaction);
        command.Parameters.Add(new NpgsqlParameter { Value = Sc.OpenSemester.ToString() });
        command.Parameters.Add(new NpgsqlParameter { Value = (long)SemesterLock.Namespace });
        ((long)(await command.ExecuteScalarAsync(Ct))!).Should().Be(1);
    }

    [Fact]
    public async Task A_second_scope_waits_until_the_first_commits()
    {
        await using var dataSource = DataSource();
        var first = await Uow(dataSource).BeginAsync(TestRlsContextProvider.System, Ct);
        await SemesterLock.AcquireAsync(first, Sc.OpenSemester, Ct);

        await using var second = await Uow(dataSource).BeginAsync(TestRlsContextProvider.System, Ct);
        var waiting = SemesterLock.AcquireAsync(second, Sc.OpenSemester, Ct);
        await Task.Delay(300, Ct);
        waiting.IsCompleted.Should().BeFalse();

        await first.CommitAsync(Ct);
        await first.DisposeAsync();
        await waiting.WaitAsync(TimeSpan.FromSeconds(10), Ct);
    }

    [Fact]
    public async Task A_waiter_fails_with_55P03_when_the_lock_timeout_runs_out()
    {
        await using var dataSource = DataSource();
        await using var first = await Uow(dataSource).BeginAsync(TestRlsContextProvider.System, Ct);
        await SemesterLock.AcquireAsync(first, Sc.OpenSemester, Ct);

        await using var second = await Uow(dataSource, TimeSpan.FromMilliseconds(200)).BeginAsync(TestRlsContextProvider.System, Ct);
        var wait = () => SemesterLock.AcquireAsync(second, Sc.OpenSemester, Ct);
        (await wait.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be("55P03");
    }
}
