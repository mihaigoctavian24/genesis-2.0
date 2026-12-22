using Genesis.Database.Tests.Infrastructure;
using Npgsql;

namespace Genesis.Database.Tests.Security;

/// <summary>
/// SRS-LEG-01 (data minimisation, N-06): the columns that hold personal data are a declared list under version
/// control (<c>Snapshots/personal-data.txt</c>). A column that looks personal and is not on the list fails the build, so
/// a new personal column is a conscious, reviewed decision (P12 §10.3).
/// </summary>
public sealed class SRS_LEG_01_PersonalDataInventoryTests(PostgresFixture fixture)
{
    private const string DeclaredFile = "personal-data.txt";

    /// <summary>Columns recognised by name (e-mail, names, titles, phone numbers, network addresses, user agents) and the few listed by hand.</summary>
    private const string InventorySql =
        """
        SELECT personal_column FROM (
        SELECT (c.table_name || '.' || c.column_name)::text AS personal_column
        FROM information_schema.columns c
        JOIN information_schema.tables t
          ON t.table_schema = c.table_schema AND t.table_name = c.table_name AND t.table_type = 'BASE TABLE'
        WHERE c.table_schema = 'genesis'
          AND (c.column_name ~ '(^|_)(email|display_name|first_name|last_name|full_name|title|phone|ip|ip_address|user_agent)$'
               OR c.table_name || '.' || c.column_name IN (
                  'teacher.full_name', 'teacher.academic_title', 'teacher.email',
                  'teacher_unavailability.reason', 'push_subscription.endpoint',
                  'exchange_job.input_file', 'exchange_job.input_filename'))
        ) found
        ORDER BY personal_column COLLATE "C"
        """;

    [Fact]
    public async Task SRS_LEG_01_every_personal_data_column_is_declared()
    {
        await using var database = await fixture.CloneAsync(nameof(SRS_LEG_01_every_personal_data_column_is_declared));

        var (undeclared, stale) = Compare(await ReadInventoryAsync(database), ReadDeclared());

        undeclared.Should().BeEmpty(because: Advice("undeclared personal-data columns"));
        stale.Should().BeEmpty(because: "the declared list names columns that no longer exist; remove them from Snapshots/" + DeclaredFile);
    }

    [Fact]
    public void SRS_LEG_01_the_declared_list_covers_the_known_personal_columns()
    {
        var declared = ReadDeclared();
        declared.Should().Contain(
        [
            "pending_student_membership.email",
            "user_invitation.email",
            "app_user.email",
            "app_user.display_name",
            "teacher.full_name",
            "teacher.email",
        ]);
        declared.Should().BeInAscendingOrder(StringComparer.Ordinal);
        declared.Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task SRS_LEG_01_an_undeclared_personal_column_is_reported()
    {
        await using var database = await fixture.CloneAsync(nameof(SRS_LEG_01_an_undeclared_personal_column_is_reported));
        await using (var connection = await database.OpenAsync(DatabaseRoles.Migrator))
        await using (var alter = new NpgsqlCommand("ALTER TABLE genesis.room ADD COLUMN phone text", connection))
        {
            await alter.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        var (undeclared, stale) = Compare(await ReadInventoryAsync(database), ReadDeclared());

        undeclared.Should().Equal("room.phone");
        stale.Should().BeEmpty();
    }

    private static (List<string> Undeclared, List<string> Stale) Compare(IReadOnlyCollection<string> actual, IReadOnlyCollection<string> declared) =>
        (actual.Except(declared, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList(),
         declared.Except(actual, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList());

    private static string Advice(string what) =>
        what + ": add each one to Snapshots/" + DeclaredFile + " with a reason, after checking minimisation in P12 section 10.3";

    private static async Task<List<string>> ReadInventoryAsync(TestDatabase database)
    {
        await using var connection = await database.OpenAsync(DatabaseRoles.Migrator);
        await using var command = new NpgsqlCommand(InventorySql, connection);
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var columns = new List<string>();
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            columns.Add(reader.GetString(0));
        }

        return columns;
    }

    /// <summary>One <c>table.column</c> per line; everything after <c>#</c> is the reason and is ignored.</summary>
    private static List<string> ReadDeclared() =>
        [.. File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Snapshots", DeclaredFile))
            .Select(line => line.Split('#', 2)[0].Trim())
            .Where(line => line.Length > 0)];
}
