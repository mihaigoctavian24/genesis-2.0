using System.Text.Json;
using Genesis.Api.Infrastructure.Idempotency;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Database.Tests.Infrastructure;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Genesis.Database.Tests.Idempotency;

/// <summary>
/// SRS-INT-COM-05 (D-43, D-57e): the response of an idempotent operation is stored in the operation's own transaction. It commits
/// with the effect and vanishes with a rollback, is private to the user, expires after 24 hours, and a concurrent request with the
/// same key waits for the first one and then replays it.
/// </summary>
public sealed class SRS_INT_COM_05_IdempotencyStoreTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly byte[] HashA = [1, 2, 3, 4];

    private TestDatabase _database = null!;
    private NpgsqlDataSource _dataSource = null!;
    private UnitOfWork _unitOfWork = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static IdempotencyStore Store() => new(Options.Create(new JsonOptions()));

    public async ValueTask InitializeAsync()
    {
        _database = await postgres.CloneAsync(nameof(SRS_INT_COM_05_IdempotencyStoreTests));
        _dataSource = NpgsqlDataSource.Create(_database.ConnectionString(DatabaseRoles.Api));
        _unitOfWork = new UnitOfWork(_dataSource, []);
    }

    public async ValueTask DisposeAsync()
    {
        await _dataSource.DisposeAsync();
        await _database.DisposeAsync();
    }

    private static string NewKey() => "key-" + Guid.NewGuid().ToString("N");

    private static RlsContext As(Guid user) => new(user, [], [], "api");

    private static IdempotencyContext Context(Guid user, string key, byte[]? hash = null) =>
        new(user, key, "POST", "/api/v1/offerings/generate", hash ?? HashA);

    private async Task<StoredResponse?> FindAsync(Guid user, string key)
    {
        await using var scope = await _unitOfWork.BeginAsync(As(user), Ct);
        return await Store().FindAsync(scope, user, key, Ct);
    }

    private async Task CompleteAndCommitAsync(Guid user, string key, byte[]? hash = null, object? body = null, string? location = null, int status = 202)
    {
        await using var scope = await _unitOfWork.BeginAsync(As(user), Ct);
        await Store().CompleteAsync(scope, Context(user, key, hash), status, body, location, Ct);
        await scope.CommitAsync(Ct);
    }

    private async Task<long> RowCountAsync(string key)
    {
        await using var session = await Session.BeginAsync(_database, DatabaseRoles.Migrator);
        return await session.ScalarAsync<long>("SELECT count(*) FROM idempotency_request WHERE key = $1", key);
    }

    [Fact]
    public async Task ACompletedResponseCommittedWithTheOperationIsFoundWithItsStatusBodyAndLocation()
    {
        var user = Guid.CreateVersion7();
        var key = NewKey();
        var runId = Guid.CreateVersion7();

        await CompleteAndCommitAsync(user, key, body: new { runId, state = "queued" }, location: $"/api/v1/runs/{runId}");

        var stored = await FindAsync(user, key);
        stored.Should().NotBeNull();
        stored!.Status.Should().Be(202);
        stored.RequestHash.Should().Equal(HashA);
        stored.Location.Should().Be($"/api/v1/runs/{runId}");
        using var body = JsonDocument.Parse(stored.Body!);
        body.RootElement.GetProperty("runId").GetGuid().Should().Be(runId);
        body.RootElement.GetProperty("state").GetString().Should().Be("queued");
    }

    [Fact]
    public async Task AScopeThatIsDisposedWithoutCommitLeavesNoRow()
    {
        var user = Guid.CreateVersion7();
        var key = NewKey();

        await using (var scope = await _unitOfWork.BeginAsync(As(user), Ct))
        {
            await Store().CompleteAsync(scope, Context(user, key), 200, null, null, Ct);
        }

        (await RowCountAsync(key)).Should().Be(0);
        (await FindAsync(user, key)).Should().BeNull();
    }

    [Fact]
    public async Task AResponseWithoutABodyOrLocationIsStoredAsSuch()
    {
        var user = Guid.CreateVersion7();
        var key = NewKey();

        await CompleteAndCommitAsync(user, key, status: 204);

        var stored = await FindAsync(user, key);
        stored.Should().NotBeNull();
        stored!.Status.Should().Be(204);
        stored.Body.Should().BeNull();
        stored.Location.Should().BeNull();
    }

    [Fact]
    public async Task AKeyIsPrivateToItsUser()
    {
        var user = Guid.CreateVersion7();
        var other = Guid.CreateVersion7();
        var key = NewKey();
        await CompleteAndCommitAsync(user, key);

        (await FindAsync(other, key)).Should().BeNull();
        await CompleteAndCommitAsync(other, key, hash: [9, 9, 9]);
        (await FindAsync(user, key))!.RequestHash.Should().Equal(HashA);
        (await FindAsync(other, key))!.RequestHash.Should().Equal(9, 9, 9);
    }

    [Fact]
    public async Task AnExpiredRowIsAbsentAndIsReplacedByTheNextCompletion()
    {
        var user = Guid.CreateVersion7();
        var key = NewKey();
        await CompleteAndCommitAsync(user, key, status: 201);
        await using (var session = await Session.BeginAsync(_database, DatabaseRoles.Migrator))
        {
            await session.ExecAsync("UPDATE idempotency_request SET expires_at = now() - interval '1 minute' WHERE key = $1", key);
            await session.CommitAsync();
        }

        (await FindAsync(user, key)).Should().BeNull();

        await CompleteAndCommitAsync(user, key, hash: [7, 7], status: 202);

        var stored = await FindAsync(user, key);
        stored.Should().NotBeNull();
        stored!.Status.Should().Be(202);
        stored.RequestHash.Should().Equal(7, 7);
        (await RowCountAsync(key)).Should().Be(1);
    }

    [Fact]
    public async Task ACompletionForALiveKeyThrowsReplayMarksTheScopeFailedAndKeepsTheFirstResponse()
    {
        var user = Guid.CreateVersion7();
        var key = NewKey();
        await CompleteAndCommitAsync(user, key, status: 202);

        await using (var scope = await _unitOfWork.BeginAsync(As(user), Ct))
        {
            var act = () => Store().CompleteAsync(scope, Context(user, key, [5]), 200, null, null, Ct);

            await act.Should().ThrowAsync<IdempotencyReplayException>();
            scope.IsFailed.Should().BeTrue();
            var commit = () => scope.CommitAsync(Ct);
            await commit.Should().ThrowAsync<InvalidOperationException>();
        }

        var stored = await FindAsync(user, key);
        stored!.Status.Should().Be(202);
        stored.RequestHash.Should().Equal(HashA);
    }

    [Fact]
    public async Task ASecondRequestWithTheSameKeyWaitsForTheFirstCommitAndThenReplaysIt()
    {
        var user = Guid.CreateVersion7();
        var key = NewKey();

        await using var first = await _unitOfWork.BeginAsync(As(user), Ct);
        await Store().CompleteAsync(first, Context(user, key), 202, new { winner = "first" }, null, Ct);

        await using var second = await _unitOfWork.BeginAsync(As(user), Ct);
        var waiting = Store().CompleteAsync(second, Context(user, key), 202, new { winner = "second" }, null, Ct);

        await Task.Delay(500, Ct);
        waiting.IsCompleted.Should().BeFalse("the second insert waits for the first transaction to end");

        await first.CommitAsync(Ct);

        var act = () => waiting;
        await act.Should().ThrowAsync<IdempotencyReplayException>();
        second.IsFailed.Should().BeTrue();
        using var body = JsonDocument.Parse((await FindAsync(user, key))!.Body!);
        body.RootElement.GetProperty("winner").GetString().Should().Be("first");
        (await RowCountAsync(key)).Should().Be(1);
    }

    [Fact]
    public async Task ARollbackOfTheFirstRequestLetsTheWaitingOneStoreItsOwnResponse()
    {
        var user = Guid.CreateVersion7();
        var key = NewKey();

        var first = await _unitOfWork.BeginAsync(As(user), Ct);
        await Store().CompleteAsync(first, Context(user, key), 202, new { winner = "first" }, null, Ct);

        await using var second = await _unitOfWork.BeginAsync(As(user), Ct);
        var waiting = Store().CompleteAsync(second, Context(user, key), 202, new { winner = "second" }, null, Ct);

        await Task.Delay(500, Ct);
        await first.DisposeAsync();
        await waiting;
        await second.CommitAsync(Ct);

        using var body = JsonDocument.Parse((await FindAsync(user, key))!.Body!);
        body.RootElement.GetProperty("winner").GetString().Should().Be("second");
    }

    [Fact]
    public async Task ARequestThatWasNeverFingerprintedCannotBeStored()
    {
        var user = Guid.CreateVersion7();
        await using var scope = await _unitOfWork.BeginAsync(As(user), Ct);

        var act = () => Store().CompleteAsync(scope, new IdempotencyContext(user, NewKey(), "POST", "/api/v1/imports", null), 202, null, null, Ct);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }
}
