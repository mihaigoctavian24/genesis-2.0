using Genesis.Api.Infrastructure.Persistence;
using Genesis.Database.Tests.Infrastructure;
using Npgsql;

namespace Genesis.Database.Tests.Persistence;

/// <summary>The admins advisory lock: two transactions serialise on it and it leaves the semester lock alone.</summary>
public sealed class IdentityLockTests(ScenarioFixture fixture) : IClassFixture<ScenarioFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private NpgsqlDataSource ApiDataSource() => NpgsqlDataSource.Create(fixture.Database.ConnectionString(DatabaseRoles.Api));

    private static async Task<long> HeldAsync(IUnitOfWorkScope scope, int classId)
    {
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM pg_locks WHERE locktype = 'advisory' AND pid = pg_backend_pid() AND granted AND mode = 'ExclusiveLock' " +
            "AND objsubid = 2 AND classid = $1::oid",
            scope.Connection, scope.Transaction);
        command.Parameters.Add(new NpgsqlParameter { Value = (long)classId });
        return (long)(await command.ExecuteScalarAsync(Ct))!;
    }

    [Fact]
    public async Task The_admins_lock_is_exclusive_and_visible_under_its_own_namespace_only()
    {
        await using var dataSource = ApiDataSource();
        await using var scope = await new UnitOfWork(dataSource, []).BeginAsync(RlsContext.Empty, ct: Ct);

        await IdentityLock.AcquireAdminsAsync(scope, Ct);

        (await HeldAsync(scope, IdentityLock.Namespace)).Should().Be(1);
        (await HeldAsync(scope, SqlHelpers.SemesterLockNamespace)).Should().Be(0, because: "the semester lock namespace is untouched");
    }

    [Fact]
    public async Task A_second_transaction_waits_until_the_first_one_ends()
    {
        await using var dataSource = ApiDataSource();
        var uow = new UnitOfWork(dataSource, []);
        var first = await uow.BeginAsync(RlsContext.Empty, ct: Ct);
        await IdentityLock.AcquireAdminsAsync(first, Ct);

        await using var second = await uow.BeginAsync(RlsContext.Empty, ct: Ct);
        var waiting = IdentityLock.AcquireAdminsAsync(second, Ct);
        await Task.Delay(750, Ct);
        waiting.IsCompleted.Should().BeFalse(because: "the first transaction still holds the admins lock");

        await first.CommitAsync(Ct);
        await first.DisposeAsync();
        await waiting.WaitAsync(TimeSpan.FromSeconds(15), Ct);
        (await HeldAsync(second, IdentityLock.Namespace)).Should().Be(1);
    }

    [Fact]
    public async Task The_wait_is_bounded_by_the_lock_timeout()
    {
        await using var dataSource = ApiDataSource();
        var options = Microsoft.Extensions.Options.Options.Create(new PersistenceOptions { LockTimeout = TimeSpan.FromMilliseconds(300) });
        var uow = new UnitOfWork(dataSource, [], options);
        await using var first = await uow.BeginAsync(RlsContext.Empty, ct: Ct);
        await IdentityLock.AcquireAdminsAsync(first, Ct);

        await using var second = await uow.BeginAsync(RlsContext.Empty, ct: Ct);
        var error = await Assert.ThrowsAsync<PostgresException>(() => IdentityLock.AcquireAdminsAsync(second, Ct));
        error.SqlState.Should().Be("55P03");
    }
}
