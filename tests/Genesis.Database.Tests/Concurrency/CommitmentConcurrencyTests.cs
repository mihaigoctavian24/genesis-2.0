using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Bookings.Application;
using Genesis.Api.Modules.Bookings.Public;
using Genesis.Database.Tests.Infrastructure;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Genesis.Database.Tests.Concurrency;

/// <summary>
/// 50 concurrent writers on overlapping commitments (SRS-NFR-SEC-01). One variant exercises the exclusion constraint alone:
/// the lock triggers are disabled on a private clone so the writers really run in parallel. The other goes through the
/// application ledger, which serializes the writers on the semester lock.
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

    [Fact]
    public async Task Fifty_concurrent_ledger_transactions_leave_no_overlapping_active_pair()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(CommitmentConcurrencyTests) + "_ledger");
        var data = clone.Data;
        await using var dataSource = new NpgsqlDataSourceBuilder(
            new NpgsqlConnectionStringBuilder(clone.Database.ConnectionString(DatabaseRoles.Api)) { MaxPoolSize = 120 }.ConnectionString).Build();
        // The writers queue on the semester lock; the timeout is generous so a slow runner does not turn waiting into semester_busy.
        var ledger = new CommitmentLedger(new UnitOfWork(dataSource, [], Options.Create(new PersistenceOptions { LockTimeout = TimeSpan.FromMinutes(2) })));
        var context = TestRlsContextProvider.ForFaculties(data.User1, data.F1);

        var barrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tasks = Enumerable.Range(0, Writers).Select(i => LedgerWriteAsync(i, ledger, context, data, barrier.Task)).ToArray();
        await Task.Delay(500, TestContext.Current.CancellationToken);
        barrier.SetResult();
        var outcomes = await Task.WhenAll(tasks);

        // Serialized on the semester lock, two ledger transactions of one semester cannot deadlock (P08 §8.5): a deadlock
        // here would mean the lock is missing or misplaced.
        outcomes.Should().OnlyContain(o => o == "committed" || o == ErrorCodes.CommitmentOverlap);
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

    private static async Task<string> LedgerWriteAsync(int index, CommitmentLedger ledger, RlsContext context, Scenario data, Task start)
    {
        await start;
        var random = new Random(2000 + index);
        var resources = new[] { ("room", data.Room1), ("room", data.Room2), ("teacher", data.Teacher1), ("teacher", data.Teacher2) };
        var drafts = new List<CommitmentDraft>();
        for (var n = random.Next(1, 4); n > 0; n--)
        {
            var (kind, resource) = resources[random.Next(resources.Length)];
            var from = SqlHelpers.At(16, 8, 0).AddMinutes(30 * random.Next(0, 6));
            drafts.Add(new CommitmentDraft(kind, resource, from, from.AddMinutes(60 + 30 * random.Next(0, 2)), "confirmed", "event", data.EventBooking, data.OpenSemester, data.F1));
        }

        try
        {
            await using var transaction = await ledger.BeginAsync(data.OpenSemester, context);
            // One draft per statement, so a clash surfaces in the middle of a transaction that has already written rows.
            foreach (var draft in drafts)
            {
                await transaction.InsertBatchAsync([draft]);
            }

            await transaction.CommitAsync();
            return "committed";
        }
        catch (CommitmentConflictException exception)
        {
            return exception.Code;
        }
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
