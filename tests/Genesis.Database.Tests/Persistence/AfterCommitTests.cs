using Genesis.Api.Infrastructure.Persistence;
using Genesis.Database.Tests.Infrastructure;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Genesis.Database.Tests.Persistence;

/// <summary>Post-commit actions of the unit of work scope: they run after the commit, once, isolated, and never after a rollback.</summary>
public sealed class AfterCommitTests(ScenarioFixture fixture) : IClassFixture<ScenarioFixture>
{
    private Scenario Sc => fixture.Data;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // The pending links are scoped to the faculty of the group; a system context may write them, like the first sign-in.
    private static RlsContext SystemContext => RlsContext.Empty with { Kind = "system_job", Channel = "system" };

    private NpgsqlDataSource ApiDataSource() => NpgsqlDataSource.Create(fixture.Database.ConnectionString(DatabaseRoles.Api));

    private static async Task InsertPendingAsync(IUnitOfWorkScope scope, Guid group, string email)
    {
        await using var command = new NpgsqlCommand(
            "INSERT INTO genesis.pending_student_membership (email, student_group_id) VALUES ($1, $2)", scope.Connection, scope.Transaction);
        command.Parameters.Add(new NpgsqlParameter { Value = email });
        command.Parameters.Add(new NpgsqlParameter { Value = group });
        await command.ExecuteNonQueryAsync(Ct);
    }

    private async Task<long> VisibleFromAnotherConnectionAsync(string email)
    {
        await using var connection = await fixture.Database.OpenAsync(DatabaseRoles.Migrator);
        await using var command = new NpgsqlCommand("SELECT count(*) FROM genesis.pending_student_membership WHERE email = $1", connection);
        command.Parameters.Add(new NpgsqlParameter { Value = email });
        return (long)(await command.ExecuteScalarAsync(Ct))!;
    }

    [Fact]
    public async Task An_action_runs_once_after_a_successful_commit_and_sees_the_committed_row()
    {
        await using var dataSource = ApiDataSource();
        var email = $"after-commit-{Guid.CreateVersion7():N}@ura.example";
        var runs = 0;
        long seen = -1;

        await using (var scope = await new UnitOfWork(dataSource, []).BeginAsync(SystemContext, ct: Ct))
        {
            await InsertPendingAsync(scope, Sc.LeafGroup, email);
            scope.AfterCommit(async _ =>
            {
                runs++;
                seen = await VisibleFromAnotherConnectionAsync(email);
            });

            runs.Should().Be(0, because: "nothing runs before the commit");
            await scope.CommitAsync(Ct);
        }

        runs.Should().Be(1);
        seen.Should().Be(1);
    }

    [Fact]
    public async Task A_cancelled_request_still_commits_and_runs_its_actions_with_an_uncancelled_token()
    {
        await using var dataSource = ApiDataSource();
        var email = $"after-commit-{Guid.CreateVersion7():N}@ura.example";
        using var aborted = new CancellationTokenSource();
        var cancelledInAction = true;

        await using (var scope = await new UnitOfWork(dataSource, []).BeginAsync(SystemContext, ct: Ct))
        {
            await InsertPendingAsync(scope, Sc.LeafGroup, email);
            scope.AfterCommit(token =>
            {
                cancelledInAction = token.CanBeCanceled;
                return ValueTask.CompletedTask;
            });

            // The client disconnects just as the commit starts.
            await aborted.CancelAsync();
            await scope.CommitAsync(aborted.Token);
        }

        cancelledInAction.Should().BeFalse();
        (await VisibleFromAnotherConnectionAsync(email)).Should().Be(1);
    }

    [Fact]
    public async Task Actions_do_not_run_when_the_scope_is_disposed_without_a_commit()
    {
        await using var dataSource = ApiDataSource();
        var runs = 0;

        await using (var scope = await new UnitOfWork(dataSource, []).BeginAsync(SystemContext, ct: Ct))
        {
            scope.AfterCommit(_ =>
            {
                runs++;
                return ValueTask.CompletedTask;
            });
        }

        runs.Should().Be(0);
    }

    [Fact]
    public async Task Actions_do_not_run_after_a_failed_step()
    {
        await using var dataSource = ApiDataSource();
        var runs = 0;

        await using (var scope = await new UnitOfWork(dataSource, []).BeginAsync(SystemContext, ct: Ct))
        {
            scope.AfterCommit(_ =>
            {
                runs++;
                return ValueTask.CompletedTask;
            });
            scope.MarkFailed();
            await Assert.ThrowsAsync<InvalidOperationException>(() => scope.CommitAsync(Ct));
        }

        runs.Should().Be(0);
    }

    [Fact]
    public async Task An_action_that_throws_is_logged_without_data_and_the_next_one_still_runs()
    {
        await using var dataSource = ApiDataSource();
        var logger = new CapturingLogger();
        var second = 0;

        await using (var scope = await new UnitOfWork(dataSource, [], logger: logger).BeginAsync(SystemContext, ct: Ct))
        {
            scope.AfterCommit(_ => throw new TimeoutException("secret-address@ura.example"));
            scope.AfterCommit(_ =>
            {
                second++;
                return ValueTask.CompletedTask;
            });

            await scope.CommitAsync(Ct);
        }

        second.Should().Be(1);
        logger.Messages.Should().ContainSingle().Which.Should().Contain("TimeoutException").And.NotContain("secret-address");
    }

    private sealed class CapturingLogger : ILogger<UnitOfWork>
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Messages.Add(formatter(state, exception));
    }
}
