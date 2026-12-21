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
/// The upgrade path of a database that already holds the published initial migration (staging, production): the later
/// migrations apply on top of existing rows, and a row that a new constraint refuses stops the migration as a whole.
/// </summary>
public sealed class MigrationUpgradeTests(PostgresFixture fixture)
{
    private const string InitialMigration = "20261222090000_InitialSchema";

    private async Task<TestDatabase> InitialOnlyAsync(string name)
    {
        var database = $"u_{name}_{Guid.NewGuid():N}"[..40].ToLowerInvariant();
        await using (var superuser = new NpgsqlConnection(fixture.SuperuserConnectionString("postgres")))
        {
            await superuser.OpenAsync(TestContext.Current.CancellationToken);
            foreach (var sql in new[] { $"CREATE DATABASE \"{database}\" OWNER {DatabaseRoles.Admin}", $"GRANT CREATE ON DATABASE \"{database}\" TO {DatabaseRoles.Admin}" })
            {
                await using var command = new NpgsqlCommand(sql, superuser);
                await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
            }
        }

        var test = new TestDatabase(fixture, database);
        var log = new StringWriter(CultureInfo.InvariantCulture);
        (await MigratorApp.RunAsync(["bootstrap", "--connection", test.ConnectionString(DatabaseRoles.Admin)], environment: null, log, TestContext.Current.CancellationToken))
            .Should().Be(0, because: log.ToString());

        var options = new DbContextOptionsBuilder<MigrationsDbContext>()
            .UseNpgsql(test.ConnectionString(DatabaseRoles.Migrator), n => n
                .MigrationsHistoryTable(MigrationsDbContext.HistoryTable, MigrationsDbContext.HistorySchema)
                .SetPostgresVersion(17, 0))
            .Options;
        await using var db = new MigrationsDbContext(options);
        await db.GetService<IMigrator>().MigrateAsync(InitialMigration, TestContext.Current.CancellationToken);
        return test;
    }

    private static async Task ExecuteAsync(TestDatabase database, string sql)
    {
        await using var connection = await database.OpenAsync(DatabaseRoles.Migrator);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    private static async Task<T> ScalarAsync<T>(TestDatabase database, string sql)
    {
        await using var connection = await database.OpenAsync(DatabaseRoles.Migrator);
        await using var command = new NpgsqlCommand(sql, connection);
        return (T)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    private static async Task<(int Exit, string Output)> MigrateAsync(TestDatabase database)
    {
        var log = new StringWriter(CultureInfo.InvariantCulture);
        var exit = await MigratorApp.RunAsync(
            ["migrate", "--connection", database.ConnectionString(DatabaseRoles.Migrator)], environment: null, log, TestContext.Current.CancellationToken);
        return (exit, log.ToString());
    }

    [Fact]
    public async Task The_later_migrations_apply_on_a_database_with_existing_rows_and_validate_their_constraints()
    {
        await using var database = await InitialOnlyAsync("upgrade_ok");
        await ExecuteAsync(database, "INSERT INTO genesis.faculty (id, short_code, name, color) VALUES (gen_random_uuid(), 'FI', 'Faculty', '#112233')");

        var (exit, output) = await MigrateAsync(database);

        exit.Should().Be(0, because: output);
        output.Should().Contain("Applied 20261222100000_ReviewHardening");
        (await ScalarAsync<bool>(database, "SELECT convalidated FROM pg_constraint WHERE conname = 'faculty_short_code_ck'")).Should().BeTrue();
    }

    [Fact]
    public async Task A_row_the_new_constraint_refuses_stops_the_whole_migration()
    {
        await using var database = await InitialOnlyAsync("upgrade_refused");
        await ExecuteAsync(database, "INSERT INTO genesis.faculty (id, short_code, name, color) VALUES (gen_random_uuid(), 'fi', 'Faculty', '#112233')");

        var (exit, output) = await MigrateAsync(database);

        exit.Should().Be(1, because: output);
        (await ScalarAsync<string>(database, "SELECT string_agg(\"MigrationId\", ',') FROM genesis_meta.\"__EFMigrationsHistory\"")).Should().Be(InitialMigration);
        (await ScalarAsync<long>(database, "SELECT count(*) FROM pg_proc WHERE proname = 'tg_commitment_source_consistent'")).Should().Be(0);
    }
}
