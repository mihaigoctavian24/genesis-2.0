using Genesis.Database.Tests.Infrastructure;
using Npgsql;

namespace Genesis.Database.Tests.Security;

/// <summary>SRS-CON-03, SRS-NFR-CMP-04: application objects live only in genesis, genesis_meta and hangfire, owned by the migrator role.</summary>
public sealed class SchemaPlacementTests(PostgresFixture fixture) : IAsyncLifetime
{
    private TestDatabase _db = null!;

    public async ValueTask InitializeAsync() => _db = await fixture.CloneAsync(nameof(SchemaPlacementTests));

    public async ValueTask DisposeAsync() => await _db.DisposeAsync();

    private async Task<List<string>> ColumnAsync(string sql)
    {
        await using var connection = await _db.OpenAsync(DatabaseRoles.Migrator);
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var values = new List<string>();
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            values.Add(reader.GetString(0));
        }

        return values;
    }

    [Fact]
    public async Task Everything_the_migrator_owns_lives_in_the_application_schemas()
    {
        var misplaced = await ColumnAsync(
            """
            SELECT n.nspname || '.' || c.relname
            FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE c.relowner = 'genesis_migrator'::regrole AND n.nspname NOT IN ('genesis', 'genesis_meta', 'hangfire')
              AND n.nspname NOT LIKE 'pg\_toast%'
            UNION ALL
            SELECT n.nspname || '.' || p.proname
            FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace
            WHERE p.proowner = 'genesis_migrator'::regrole AND n.nspname NOT IN ('genesis', 'genesis_meta', 'hangfire')
            UNION ALL
            SELECT n.nspname || '.' || t.typname
            FROM pg_type t JOIN pg_namespace n ON n.oid = t.typnamespace
            WHERE t.typowner = 'genesis_migrator'::regrole AND n.nspname NOT IN ('genesis', 'genesis_meta', 'hangfire')
              AND n.nspname NOT LIKE 'pg\_toast%'
            ORDER BY 1
            """);
        misplaced.Should().BeEmpty();
    }

    [Fact]
    public async Task The_application_schemas_are_owned_by_the_migrator()
    {
        var owners = await ColumnAsync(
            "SELECT nspname || ':' || pg_get_userbyid(nspowner) FROM pg_namespace WHERE nspname IN ('genesis', 'genesis_meta', 'hangfire') ORDER BY nspname COLLATE \"C\"");
        owners.Should().Equal("genesis:genesis_migrator", "genesis_meta:genesis_migrator", "hangfire:genesis_migrator");
    }

    [Fact]
    public async Task The_migrations_history_table_lives_only_in_genesis_meta()
    {
        var found = await ColumnAsync(
            "SELECT n.nspname FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE c.relname = '__EFMigrationsHistory' AND c.relkind = 'r' ORDER BY 1");
        found.Should().Equal("genesis_meta");
    }

    [Fact]
    public async Task Schema_public_holds_no_application_object()
    {
        var found = await ColumnAsync(
            """
            SELECT c.relname FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = 'public' AND c.relkind IN ('r', 'p', 'v', 'm', 'S', 'f')
            UNION ALL
            SELECT p.proname FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace
            WHERE n.nspname = 'public' AND NOT EXISTS (SELECT 1 FROM pg_depend d WHERE d.objid = p.oid AND d.deptype = 'e')
            """);
        found.Should().BeEmpty();
    }
}
