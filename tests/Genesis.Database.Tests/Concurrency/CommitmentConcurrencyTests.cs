using Genesis.Database.Tests.Infrastructure;
using Npgsql;

namespace Genesis.Database.Tests.Concurrency;

/// <summary>
/// The exclusion constraint alone, without the semester lock: the lock triggers are disabled on a private clone so the
/// 50 writers really run in parallel (the lock-serialized variant belongs to the application ledger tests).
/// </summary>
public sealed class CommitmentConcurrencyTests(PostgresFixture fixture)
{
    private const int Writers = 50;

    [Fact]
    public async Task Fifty_concurrent_transactions_with_overlapping_commitments_leave_no_overlapping_active_pair()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(CommitmentConcurrencyTests), disableLockTriggers: true);
        var data = clone.Data;
        var connectionString = new NpgsqlConnectionStringBuilder(clone.Database.ConnectionString(DatabaseRoles.Migrator))
        {
            MaxPoolSize = 120,
        }.ConnectionString;

        var barrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tasks = Enumerable.Range(0, Writers).Select(i => WriteAsync(i, connectionString, data, barrier.Task)).ToArray();
        await Task.Delay(500, TestContext.Current.CancellationToken);
        barrier.SetResult();
        var outcomes = await Task.WhenAll(tasks);

        outcomes.Should().OnlyContain(o => o == "committed" || o == "23P01" || o == "40P01");
        outcomes.Should().Contain("committed");

        await using var check = await Session.BeginAsync(clone.Database, DatabaseRoles.Migrator);
        var overlapping = await check.ScalarAsync<long>(
            """
            SELECT count(*) FROM commitment a
              JOIN commitment b ON a.id < b.id AND a.resource_kind = b.resource_kind AND a.resource_id = b.resource_id AND a.during && b.during
             WHERE a.status <> 'cancelled' AND b.status <> 'cancelled' AND a.override_id IS NULL AND b.override_id IS NULL
            """);
        overlapping.Should().Be(0);
        (await check.ScalarAsync<long>("SELECT count(*) FROM commitment")).Should().BeGreaterThan(0);
    }

    private static async Task<string> WriteAsync(int index, string connectionString, Scenario data, Task start)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await start;

        var random = new Random(1000 + index);
        var resources = new[] { ("room", data.Room1), ("room", data.Room2), ("teacher", data.Teacher1), ("teacher", data.Teacher2) };
        await using var transaction = await connection.BeginTransactionAsync();
        var session = SessionFor(connection, transaction);
        try
        {
            for (var n = random.Next(1, 4); n > 0; n--)
            {
                var (kind, resource) = resources[random.Next(resources.Length)];
                var from = SqlHelpers.At(16, 8, 0).AddMinutes(30 * random.Next(0, 6));
                await data.InsertCommitmentAsync(session, kind, resource, from, from.AddMinutes(60 + 30 * random.Next(0, 2)));
            }

            await transaction.CommitAsync();
            return "committed";
        }
        catch (PostgresException exception)
        {
            await transaction.RollbackAsync();
            return exception.SqlState;
        }
    }

    private static Session SessionFor(NpgsqlConnection connection, NpgsqlTransaction transaction) =>
        Session.Wrap(connection, transaction);
}
