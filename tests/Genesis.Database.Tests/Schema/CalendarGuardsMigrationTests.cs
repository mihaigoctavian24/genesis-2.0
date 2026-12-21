using System.Globalization;
using Genesis.Database.Tests.Infrastructure;
using Genesis.Migrator;
using Genesis.Migrator.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace Genesis.Database.Tests.Schema;

/// <summary>
/// The CalendarGuards migration applied on top of the state staging already holds (ReviewHardening): the two
/// read-only check functions exist afterwards, answer from the rows the API role can see, and are executable by the
/// API role only.
/// </summary>
public sealed class CalendarGuardsMigrationTests(PostgresFixture fixture)
{
    private const string StagingMigration = "20261222100000_ReviewHardening";

    private const string PublishedFunction = "genesis.semester_has_published_timetable";

    private const string InUseFunction = "genesis.delivery_period_in_use";

    private async Task<(TestDatabase Database, Scenario Data)> StagingStateAsync(string name)
    {
        var databaseName = $"cg_{name}_{Guid.NewGuid():N}".ToLowerInvariant();
        await using (var superuser = new NpgsqlConnection(fixture.SuperuserConnectionString("postgres")))
        {
            await superuser.OpenAsync(TestContext.Current.CancellationToken);
            foreach (var sql in new[] { $"CREATE DATABASE \"{databaseName}\" OWNER {DatabaseRoles.Admin}", $"GRANT CREATE ON DATABASE \"{databaseName}\" TO {DatabaseRoles.Admin}" })
            {
                await using var command = new NpgsqlCommand(sql, superuser);
                await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
            }
        }

        var database = new TestDatabase(fixture, databaseName);
        var log = new StringWriter(CultureInfo.InvariantCulture);
        (await MigratorApp.RunAsync(["bootstrap", "--connection", database.ConnectionString(DatabaseRoles.Admin)], environment: null, log, TestContext.Current.CancellationToken))
            .Should().Be(0, because: log.ToString());

        var options = new DbContextOptionsBuilder<MigrationsDbContext>()
            .UseNpgsql(database.ConnectionString(DatabaseRoles.Migrator), n => n
                .MigrationsHistoryTable(MigrationsDbContext.HistoryTable, MigrationsDbContext.HistorySchema)
                .SetPostgresVersion(17, 0))
            .Options;
        await using (var db = new MigrationsDbContext(options))
        {
            await db.GetService<IMigrator>().MigrateAsync(StagingMigration, TestContext.Current.CancellationToken);
        }

        return (database, await ScenarioBuilder.BuildAsync(database));
    }

    private static async Task<(int Exit, string Output)> MigrateAsync(TestDatabase database)
    {
        var log = new StringWriter(CultureInfo.InvariantCulture);
        var exit = await MigratorApp.RunAsync(
            ["migrate", "--connection", database.ConnectionString(DatabaseRoles.Migrator)], environment: null, log, TestContext.Current.CancellationToken);
        return (exit, log.ToString());
    }

    private static async Task<bool> AskAsync(TestDatabase database, string role, string function, Guid argument)
    {
        await using var s = await Session.BeginAsync(database, role);
        return await s.ScalarAsync<bool>($"SELECT {function}($1)", argument);
    }

    [Fact]
    public async Task Upgrading_from_the_staging_state_applies_the_migration_once_and_a_second_run_is_a_no_op()
    {
        var (database, _) = await StagingStateAsync("apply");
        await using (database)
        {
            var (exit, output) = await MigrateAsync(database);
            exit.Should().Be(0, because: output);
            output.Should().Contain("Applied 20261223090000_CalendarGuards");

            var (secondExit, secondOutput) = await MigrateAsync(database);
            secondExit.Should().Be(0, because: secondOutput);
            secondOutput.Should().Contain("No pending migrations.");

            await using var s = await Session.BeginAsync(database, DatabaseRoles.Migrator);
            (await s.ScalarAsync<long>("SELECT count(*) FROM genesis_meta.\"__EFMigrationsHistory\" WHERE \"MigrationId\" <= '20261223090000_CalendarGuards'")).Should().Be(3);
            (await s.ScalarAsync<long>(
                "SELECT count(*) FROM pg_proc p WHERE p.pronamespace = 'genesis'::regnamespace " +
                "AND p.proname IN ('semester_has_published_timetable', 'delivery_period_in_use') " +
                "AND NOT p.prosecdef AND p.provolatile = 's' AND p.proconfig @> ARRAY['search_path=genesis, pg_temp']")).Should().Be(2);
        }
    }

    [Fact]
    public async Task A_semester_has_a_published_timetable_only_for_published_or_superseded_versions()
    {
        var (database, sc) = await StagingStateAsync("published");
        await using (database)
        {
            (await MigrateAsync(database)).Exit.Should().Be(0);

            // the scenario holds only draft versions
            (await AskAsync(database, DatabaseRoles.Api, PublishedFunction, sc.OpenSemester)).Should().BeFalse();

            await using (var owner = await Session.BeginAsync(database, DatabaseRoles.Migrator))
            {
                await owner.ExecAsync("UPDATE timetable_version SET status = 'candidate' WHERE id = $1", sc.Version1);
                await owner.CommitAsync();
            }

            (await AskAsync(database, DatabaseRoles.Api, PublishedFunction, sc.OpenSemester)).Should().BeFalse();

            await using (var owner = await Session.BeginAsync(database, DatabaseRoles.Migrator))
            {
                await owner.ExecAsync("UPDATE timetable_version SET status = 'published', published_at = now() WHERE id = $1", sc.Version1);
                await owner.CommitAsync();
            }

            (await AskAsync(database, DatabaseRoles.Api, PublishedFunction, sc.OpenSemester)).Should().BeTrue();
            (await AskAsync(database, DatabaseRoles.Api, PublishedFunction, sc.ArchivedSemester)).Should().BeFalse();

            await using (var owner = await Session.BeginAsync(database, DatabaseRoles.Migrator))
            {
                await owner.ExecAsync("UPDATE timetable_version SET status = 'superseded' WHERE id = $1", sc.Version1);
                await owner.CommitAsync();
            }

            (await AskAsync(database, DatabaseRoles.Api, PublishedFunction, sc.OpenSemester)).Should().BeTrue();
        }
    }

    [Fact]
    public async Task A_delivery_period_is_in_use_exactly_when_an_offering_references_it()
    {
        var (database, sc) = await StagingStateAsync("inuse");
        await using (database)
        {
            (await MigrateAsync(database)).Exit.Should().Be(0);

            var spare = Guid.CreateVersion7();
            await using (var owner = await Session.BeginAsync(database, DatabaseRoles.Migrator))
            {
                await owner.ExecAsync(
                    "INSERT INTO delivery_period (id, semester_id, code, label, first_week, last_week, week_mask, is_default) VALUES ($1, $2, 'M2', 'Module two', 8, 14, 16256, false)",
                    spare, sc.OpenSemester);
                await owner.CommitAsync();
            }

            (await AskAsync(database, DatabaseRoles.Api, InUseFunction, sc.DeliveryM1)).Should().BeTrue();
            (await AskAsync(database, DatabaseRoles.Api, InUseFunction, spare)).Should().BeFalse();
            (await AskAsync(database, DatabaseRoles.Api, InUseFunction, Guid.CreateVersion7())).Should().BeFalse();
        }
    }

    [Fact]
    public async Task Only_the_api_role_may_execute_the_functions()
    {
        var (database, sc) = await StagingStateAsync("acl");
        await using (database)
        {
            (await MigrateAsync(database)).Exit.Should().Be(0);

            await using var s = await Session.BeginAsync(database, DatabaseRoles.Migrator);
            foreach (var function in new[] { $"{PublishedFunction}(uuid)", $"{InUseFunction}(uuid)" })
            {
                (await s.ScalarAsync<bool>("SELECT has_function_privilege($1, $2, 'EXECUTE')", DatabaseRoles.Api, function)).Should().BeTrue(function);
                foreach (var role in new[] { DatabaseRoles.Worker, DatabaseRoles.Anon, DatabaseRoles.Authenticated })
                {
                    (await s.ScalarAsync<bool>("SELECT has_function_privilege($1, $2, 'EXECUTE')", role, function)).Should().BeFalse($"{role} on {function}");
                }
            }

            // the worker can log in: calling the function is refused, not merely unlisted
            await using var worker = await Session.BeginAsync(database, DatabaseRoles.Worker);
            await worker.ExpectErrorAsync("42501", null, $"SELECT {PublishedFunction}($1)", sc.OpenSemester);
            await worker.ExpectErrorAsync("42501", null, $"SELECT {InUseFunction}($1)", sc.DeliveryM1);
        }
    }
}
