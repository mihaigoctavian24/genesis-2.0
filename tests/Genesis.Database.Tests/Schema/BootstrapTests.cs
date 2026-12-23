using System.Globalization;
using Genesis.Database.Tests.Infrastructure;
using Genesis.Migrator;
using Npgsql;

namespace Genesis.Database.Tests.Schema;

public sealed class BootstrapTests(PostgresFixture fixture) : IAsyncLifetime
{
    private TestDatabase _db = null!;

    public async ValueTask InitializeAsync() => _db = await fixture.CloneAsync(nameof(BootstrapTests));

    public async ValueTask DisposeAsync() => await _db.DisposeAsync();

    private static readonly string[] GenesisRoles = [DatabaseRoles.Migrator, DatabaseRoles.Api, DatabaseRoles.Worker];
    private static readonly string[] Schemas = ["genesis", "genesis_meta", "hangfire"];

    private async Task<T> ScalarAsync<T>(string role, string sql)
    {
        await using var connection = await _db.OpenAsync(role);
        await using var command = new NpgsqlCommand(sql, connection);
        return (T)(await command.ExecuteScalarAsync())!;
    }

    private async Task<string> SnapshotAsync()
    {
        await using var connection = await _db.OpenAsync(DatabaseRoles.Admin);
        await using var command = new NpgsqlCommand(
            """
            SELECT string_agg(x, ';' ORDER BY x) FROM (
              SELECT 'r:' || rolname || ':' || rolsuper || rolbypassrls || rolinherit || rolcanlogin AS x
                FROM pg_roles WHERE rolname IN ('genesis_migrator','genesis_api','genesis_worker')
              UNION ALL
              SELECT 's:' || nspname || ':' || pg_get_userbyid(nspowner) || ':' || coalesce(nspacl::text, '')
                FROM pg_namespace WHERE nspname IN ('genesis','genesis_meta','hangfire')
            ) s
            """,
            connection);
        return (string)(await command.ExecuteScalarAsync())!;
    }

    private Dictionary<string, string> PasswordEnvironment() => new()
    {
        ["GENESIS_MIGRATOR_PASSWORD"] = fixture.PasswordFor(DatabaseRoles.Migrator),
        ["GENESIS_API_PASSWORD"] = fixture.PasswordFor(DatabaseRoles.Api),
        ["GENESIS_WORKER_PASSWORD"] = fixture.PasswordFor(DatabaseRoles.Worker),
    };

    [Fact]
    public async Task BootstrapRunAgainIsIdempotent()
    {
        var before = await SnapshotAsync();
        var output = new StringWriter(CultureInfo.InvariantCulture);

        var exit = await MigratorApp.RunAsync(
            ["bootstrap", "--connection", _db.ConnectionString(DatabaseRoles.Admin)], PasswordEnvironment(), output, TestContext.Current.CancellationToken);

        exit.Should().Be(0, output.ToString());
        (await SnapshotAsync()).Should().Be(before);
    }

    [Fact]
    public async Task AdminIsNotASuperuser()
    {
        var superuser = await ScalarAsync<bool>(DatabaseRoles.Admin, "SELECT rolsuper FROM pg_roles WHERE rolname = current_user");
        superuser.Should().BeFalse();
    }

    [Theory]
    [InlineData(DatabaseRoles.Migrator)]
    [InlineData(DatabaseRoles.Api)]
    [InlineData(DatabaseRoles.Worker)]
    public async Task RolesAreNeitherSuperuserNorBypassRls(string role)
    {
        var flags = await ScalarAsync<string>(
            DatabaseRoles.Admin, $"SELECT rolsuper::text || ',' || rolbypassrls::text FROM pg_roles WHERE rolname = '{role}'");
        flags.Should().Be("false,false");
    }

    [Theory]
    [InlineData(DatabaseRoles.Api)]
    [InlineData(DatabaseRoles.Worker)]
    public async Task RuntimeRolesDoNotInherit(string role)
    {
        var inherit = await ScalarAsync<bool>(DatabaseRoles.Admin, $"SELECT rolinherit FROM pg_roles WHERE rolname = '{role}'");
        inherit.Should().BeFalse();
    }

    [Fact]
    public async Task SchemasAreOwnedByTheMigratorWhichCannotCreateInTheDatabase()
    {
        foreach (var schema in Schemas)
        {
            var owner = await ScalarAsync<string>(
                DatabaseRoles.Admin, $"SELECT pg_get_userbyid(nspowner) FROM pg_namespace WHERE nspname = '{schema}'");
            owner.Should().Be(DatabaseRoles.Migrator, schema);
        }

        var canCreate = await ScalarAsync<bool>(
            DatabaseRoles.Admin, "SELECT has_database_privilege('genesis_migrator', current_database(), 'CREATE')");
        canCreate.Should().BeFalse();
    }

    [Fact]
    public async Task RuntimeSessionsUseUtcAndTheGenesisSearchPath()
    {
        (await ScalarAsync<string>(DatabaseRoles.Api, "SHOW timezone")).Should().Be("UTC");
        (await ScalarAsync<string>(DatabaseRoles.Api, "SHOW search_path")).Should().StartWith("genesis, extensions");
    }

    [Theory]
    [InlineData(DatabaseRoles.Api, "1min")]
    [InlineData(DatabaseRoles.Worker, "1min")]
    [InlineData(DatabaseRoles.Migrator, "0")]
    public async Task RuntimeSessionsEndTransactionsLeftIdle(string role, string expected)
    {
        // B-WR-01: an abandoned transaction cannot keep the semester lock and a pooled connection forever.
        (await ScalarAsync<string>(role, "SHOW idle_in_transaction_session_timeout")).Should().Be(expected);
    }

    [Fact]
    public async Task TheMigratorCannotChangeTheRuntimeRolesSettings()
    {
        // Why the timeout lives in bootstrap and not in a migration: role settings need CREATEROLE.
        await using var connection = await _db.OpenAsync(DatabaseRoles.Migrator);
        await using var command = new NpgsqlCommand("ALTER ROLE genesis_api SET idle_in_transaction_session_timeout = '5min'", connection);
        var error = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken));
        error.SqlState.Should().Be("42501");
    }

    [Fact]
    public async Task MigrateAppliesTheInitialMigrationOnce()
    {
        var historyRows = await ScalarAsync<long>(
            DatabaseRoles.Admin, "SELECT count(*) FROM genesis_meta.\"__EFMigrationsHistory\" WHERE \"MigrationId\" = '20261222090000_InitialSchema'");
        historyRows.Should().Be(1);

        var output = new StringWriter(CultureInfo.InvariantCulture);
        var exit = await MigratorApp.RunAsync(
            ["migrate", "--connection", _db.ConnectionString(DatabaseRoles.Migrator)], environment: null, output, TestContext.Current.CancellationToken);

        exit.Should().Be(0, output.ToString());
        output.ToString().Should().Contain("No pending migrations.");
        (await ScalarAsync<string>(DatabaseRoles.Admin, "SELECT string_agg(\"MigrationId\", ',' ORDER BY \"MigrationId\") FROM genesis_meta.\"__EFMigrationsHistory\""))
            .Should().Be("20261222090000_InitialSchema,20261222100000_ReviewHardening,20261223090000_CalendarGuards,20261224090000_CalendarReviewHardening,20261225090000_SemesterDatesGuard,20261226090000_PendingStudentMembership,20261227090000_PendingMembershipScope,20261228090000_RegistrySpaces,20261229090000_RegistryAcademic,20261230090000_RegistryRls,20261231180000_AcademicReviewFixes,20261231190000_SpacesReviewFixes,20270102090000_InterfaceFields");
        (await ScalarAsync<bool>(DatabaseRoles.Admin, "SELECT to_regclass('public.\"__EFMigrationsHistory\"') IS NULL")).Should().BeTrue();
    }

    [Theory]
    [InlineData(DatabaseRoles.Anon)]
    [InlineData(DatabaseRoles.Authenticated)]
    public async Task SupabaseApiRolesHaveNoUsageOnApplicationSchemas(string role)
    {
        foreach (var schema in Schemas)
        {
            var usage = await ScalarAsync<bool>(
                DatabaseRoles.Admin, $"SELECT has_schema_privilege('{role}', '{schema}', 'USAGE')");
            usage.Should().BeFalse($"{role} on {schema}");
        }
    }

    [Fact]
    public async Task GeneratedPasswordsAuthenticate()
    {
        foreach (var role in GenesisRoles)
        {
            await using var connection = await _db.OpenAsync(role);
            connection.State.Should().Be(System.Data.ConnectionState.Open, role);
        }
    }
}
