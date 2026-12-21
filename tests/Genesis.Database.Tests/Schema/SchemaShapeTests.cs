using Genesis.Database.Tests.Infrastructure;
using Npgsql;

namespace Genesis.Database.Tests.Schema;

public sealed class SchemaShapeTests(PostgresFixture fixture) : IAsyncLifetime
{
    private TestDatabase _db = null!;

    public async ValueTask InitializeAsync() => _db = await fixture.CloneAsync(nameof(SchemaShapeTests));

    public async ValueTask DisposeAsync() => await _db.DisposeAsync();

    public static TheoryData<string> SpacesAndInstitutionTables() =>
        ["institution", "faculty", "building", "room_feature_definition"];

    public static TheoryData<string> CalendarTables() =>
        ["academic_year", "semester", "teaching_week", "delivery_period", "calendar_exception", "planning_phase", "time_grid"];

    public static TheoryData<string> AcademicStructureTables() =>
        ["department", "program", "student_group", "course", "course_offering", "offering_audience",
         "offering_component", "component_section", "section_group", "section_teacher"];

    private async Task<T> ScalarAsync<T>(string sql)
    {
        await using var connection = await _db.OpenAsync(DatabaseRoles.Admin);
        await using var command = new NpgsqlCommand(sql, connection);
        return (T)(await command.ExecuteScalarAsync())!;
    }

    private async Task AssertTableExistsAsync(string table) =>
        Assert.True(
            await ScalarAsync<bool>($"SELECT to_regclass('genesis.{table}') IS NOT NULL"),
            $"genesis.{table} is missing");

    [Theory]
    [MemberData(nameof(SpacesAndInstitutionTables))]
    public Task InstitutionAndSpacesTableExists(string table) => AssertTableExistsAsync(table);

    [Theory]
    [MemberData(nameof(CalendarTables))]
    public Task CalendarTableExists(string table) => AssertTableExistsAsync(table);

    [Theory]
    [MemberData(nameof(AcademicStructureTables))]
    public Task AcademicStructureTableExists(string table) => AssertTableExistsAsync(table);

    [Fact]
    public async Task NoApplicationRelationInPublicSchema()
    {
        var count = await ScalarAsync<long>(
            """
            SELECT count(*) FROM pg_class c
            JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = 'public' AND c.relkind IN ('r', 'p')
              AND NOT EXISTS (SELECT 1 FROM pg_depend d WHERE d.objid = c.oid AND d.deptype = 'e')
            """);
        Assert.Equal(0, count);
    }

    [Fact]
    public async Task ContextFunctionsExistAndTolerateMissingContext()
    {
        Assert.Equal(7L, await ScalarAsync<long>(
            "SELECT count(*) FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace WHERE n.nspname = 'genesis' AND p.proname LIKE 'ctx\\_%'"));
        Assert.True(await ScalarAsync<bool>("SELECT genesis.ctx_user_id() IS NULL"));
        Assert.Equal("{}", await ScalarAsync<string>("SELECT genesis.ctx_faculty_ids()::text"));
        Assert.Equal("user", await ScalarAsync<string>("SELECT genesis.ctx_kind()"));
    }

    [Fact]
    public async Task InstitutionRejectsSecondRowAndInconsistentDomains()
    {
        await using var connection = await _db.OpenAsync(DatabaseRoles.Migrator);
        await Assert.ThrowsAsync<PostgresException>(async () =>
        {
            await using var command = new NpgsqlCommand(
                "INSERT INTO genesis.institution (id, name, short_name) VALUES (gen_random_uuid(), 'X', 'X')", connection);
            await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        });
        foreach (var values in new[]
        {
            "'{a.example}', '{b.example}'",
            "'{A.example}', '{}'",
            "'{x@a.example}', '{}'",
            "'{a.example, NULL}', '{}'",
        })
        {
            await Assert.ThrowsAsync<PostgresException>(async () =>
            {
                await using var command = new NpgsqlCommand(
                    $"INSERT INTO genesis.institution (id, name, short_name, allowed_email_domains, student_email_domains) VALUES ('00000000-0000-0000-0000-000000000001', 'X', 'X', {values})",
                    connection);
                await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
            });
        }
        await using var ok = new NpgsqlCommand(
            "INSERT INTO genesis.institution (id, name, short_name, allowed_email_domains, student_email_domains) VALUES ('00000000-0000-0000-0000-000000000001', 'X', 'X', '{a.example, s.a.example}', '{s.a.example}')",
            connection);
        Assert.Equal(1, await ok.ExecuteNonQueryAsync(TestContext.Current.CancellationToken));
    }
}
