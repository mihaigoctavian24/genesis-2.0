using System.Globalization;
using Genesis.Database.Tests.Infrastructure;
using Genesis.Migrator;
using Npgsql;

namespace Genesis.Database.Tests.Security;

/// <summary>
/// <c>genesis-migrator verify</c> (SRS-NFR-SEC-02, T-02): the security invariants hold on a fresh database and each
/// weakening of the security surface makes the command exit 1 and name the invariant.
/// </summary>
public sealed class SecurityInventoryTests(PostgresFixture fixture)
{
    private static async Task<(int Exit, string Output)> VerifyAsync(TestDatabase database)
    {
        var log = new StringWriter(CultureInfo.InvariantCulture);
        var exit = await MigratorApp.RunAsync(
            ["verify", "--connection", database.ConnectionString(DatabaseRoles.Migrator)], environment: null, log, TestContext.Current.CancellationToken);
        return (exit, log.ToString());
    }

    private static async Task ExecuteAsync(TestDatabase database, string role, string sql)
    {
        await using var connection = await database.OpenAsync(role);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Verify_passes_on_a_freshly_migrated_database()
    {
        await using var database = await fixture.CloneAsync(nameof(Verify_passes_on_a_freshly_migrated_database));
        var (exit, output) = await VerifyAsync(database);
        exit.Should().Be(0, because: output);
        output.Should().Contain("verify passed");
    }

    [Fact]
    public async Task A_password_in_the_connection_argument_draws_a_warning_and_the_environment_variable_does_not()
    {
        // A-IN-05: arguments are visible in the process list and the shell history.
        await using var database = await fixture.CloneAsync(nameof(A_password_in_the_connection_argument_draws_a_warning_and_the_environment_variable_does_not));
        var (_, fromArgument) = await VerifyAsync(database);
        fromArgument.Should().Contain("warning: --connection carries a password");

        var log = new StringWriter(CultureInfo.InvariantCulture);
        var exit = await MigratorApp.RunAsync(
            ["verify"], new Dictionary<string, string> { ["GENESIS_DB_CONNECTION"] = database.ConnectionString(DatabaseRoles.Migrator) }, log, TestContext.Current.CancellationToken);
        exit.Should().Be(0, because: log.ToString());
        log.ToString().Should().NotContain("warning");
    }

    [Theory]
    [InlineData(DatabaseRoles.Migrator, "ALTER TABLE genesis.room DISABLE ROW LEVEL SECURITY", "row_level_security_enabled_and_not_forced", "room")]
    [InlineData(DatabaseRoles.Migrator, "ALTER TABLE genesis.room FORCE ROW LEVEL SECURITY", "row_level_security_enabled_and_not_forced", "room")]
    [InlineData(DatabaseRoles.Migrator, "GRANT USAGE ON SCHEMA genesis TO anon", "api_roles_have_no_rights_on_application_schemas", "anon")]
    [InlineData(DatabaseRoles.Migrator, "GRANT SELECT ON genesis.room TO authenticated", "api_roles_have_no_rights_on_application_schemas", "authenticated")]
    [InlineData(DatabaseRoles.Admin, "CREATE TABLE public.stray_table (id int)", "no_application_objects_in_public", "stray_table")]
    [InlineData(DatabaseRoles.Migrator, "CREATE TABLE genesis.extra_table (id int)", "table_count_is_63", "64")]
    [InlineData(DatabaseRoles.Migrator, "DROP POLICY api_all ON genesis.room", "api_all_policy_count_is_45", "44")]
    [InlineData(DatabaseRoles.Migrator, "GRANT EXECUTE ON FUNCTION genesis.ctx_kind() TO PUBLIC", "public_has_no_execute_on_genesis_functions", "genesis.ctx_kind()")]
    [InlineData(DatabaseRoles.Migrator, "ALTER FUNCTION genesis.tg_placement_guard() RESET search_path", "security_definer_functions_pin_search_path", "genesis.tg_placement_guard()")]
    [InlineData(DatabaseRoles.Migrator, "GRANT UPDATE ON genesis.audit_event TO genesis_api", "audit_event_not_writable_by_runtime_roles", "genesis_api | UPDATE")]
    [InlineData(DatabaseRoles.Migrator, "GRANT TRUNCATE ON genesis.audit_event TO genesis_worker", "audit_event_not_writable_by_runtime_roles", "genesis_worker | TRUNCATE")]
    [InlineData(DatabaseRoles.Migrator, "GRANT UPDATE (seed) ON genesis.generation_run TO genesis_worker", "worker_privileges_are_the_expected_set", "column generation_run.seed UPDATE")]
    [InlineData(DatabaseRoles.Migrator, "GRANT SELECT ON genesis.app_user TO genesis_worker", "worker_privileges_are_the_expected_set", "table app_user SELECT")]
    public async Task A_weakened_security_surface_makes_verify_fail_and_name_the_invariant(string role, string mutation, string invariant, string evidence)
    {
        await using var database = await fixture.CloneAsync("verify_mutation");
        await ExecuteAsync(database, role, mutation);
        var (exit, output) = await VerifyAsync(database);
        exit.Should().Be(1, because: output);
        output.Should().Contain($"FAIL {invariant}").And.Contain(evidence);
    }

    [Theory]
    [InlineData("ALTER ROLE genesis_api BYPASSRLS")]
    [InlineData("ALTER ROLE genesis_worker SUPERUSER")]
    public async Task A_genesis_role_with_BYPASSRLS_or_superuser_makes_verify_fail_and_name_the_invariant(string mutation)
    {
        // Roles are cluster-wide: the mutation runs in a container of its own so it cannot weaken the shared one under parallel tests.
        await using var isolated = new PostgresFixture();
        await isolated.InitializeAsync();
        try
        {
            await using var database = await isolated.CloneAsync("verify_role_mutation");
            await using (var superuser = new NpgsqlConnection(isolated.SuperuserConnectionString("postgres")))
            {
                await superuser.OpenAsync(TestContext.Current.CancellationToken);
                await using var command = new NpgsqlCommand(mutation, superuser);
                await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
            }

            var log = new StringWriter(CultureInfo.InvariantCulture);
            var exit = await MigratorApp.RunAsync(
                ["verify", "--connection", database.ConnectionString(DatabaseRoles.Migrator)], environment: null, log, TestContext.Current.CancellationToken);

            var role = mutation.Split(' ')[2];
            exit.Should().Be(1, because: log.ToString());
            log.ToString().Should().Contain("FAIL genesis_roles_are_not_superuser_or_bypassrls").And.Contain(role);
        }
        finally
        {
            await isolated.DisposeAsync();
        }
    }

    [Fact]
    public async Task An_object_of_another_owner_in_an_application_schema_makes_verify_fail()
    {
        await using var database = await fixture.CloneAsync(nameof(An_object_of_another_owner_in_an_application_schema_makes_verify_fail));
        await ExecuteAsync(database, DatabaseRoles.Admin, "ALTER TABLE genesis.faculty OWNER TO genesis_admin");
        var (exit, output) = await VerifyAsync(database);
        exit.Should().Be(1, because: output);
        output.Should().Contain("FAIL application_objects_owned_by_migrator").And.Contain("genesis.faculty");
    }
}
