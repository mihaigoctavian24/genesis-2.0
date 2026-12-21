using System.Globalization;
using Genesis.Database.Tests.Infrastructure;
using Genesis.Migrator;
using Npgsql;

namespace Genesis.Database.Tests.Init;

/// <summary>
/// <c>genesis-migrator init</c> (SRS-ADM-01, SRS-ADM-02, SRS-AUD-02, UC-AD-01): institution, faculties and the first
/// invitations, idempotent, refused for another institution, audited as the system.
/// </summary>
public sealed class InitScriptTests(PostgresFixture fixture)
{
    private static string ConfigPath(string name) => Path.Combine(AppContext.BaseDirectory, "deploy", "init", name);

    private static async Task<(int Exit, string Output)> InitAsync(TestDatabase database, string file)
    {
        var log = new StringWriter(CultureInfo.InvariantCulture);
        var exit = await MigratorApp.RunAsync(
            ["init", "--file", file, "--connection", database.ConnectionString(DatabaseRoles.Migrator)],
            environment: null, log, TestContext.Current.CancellationToken);
        return (exit, log.ToString());
    }

    private static async Task<T> ScalarAsync<T>(TestDatabase database, string sql)
    {
        await using var connection = await database.OpenAsync(DatabaseRoles.Migrator);
        await using var command = new NpgsqlCommand(sql, connection);
        return (T)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    private static async Task ExecuteAsync(TestDatabase database, string sql)
    {
        await using var connection = await database.OpenAsync(DatabaseRoles.Migrator);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    private static string WriteVariant(Func<string, string> change)
    {
        var path = Path.Combine(Path.GetTempPath(), $"genesis-init-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, change(File.ReadAllText(ConfigPath("example.json"))));
        return path;
    }

    private static async Task<(long Faculties, long Invitations, long Audit, string Institution)> SnapshotAsync(TestDatabase database) =>
        (await ScalarAsync<long>(database, "SELECT count(*) FROM genesis.faculty"),
         await ScalarAsync<long>(database, "SELECT count(*) FROM genesis.user_invitation"),
         await ScalarAsync<long>(database, "SELECT count(*) FROM genesis.audit_event"),
         await ScalarAsync<string>(database, "SELECT name || '|' || array_to_string(allowed_email_domains, ',') FROM genesis.institution"));

    [Fact]
    public async Task First_run_fills_the_institution_creates_faculties_and_invitations()
    {
        await using var database = await fixture.CloneAsync(nameof(First_run_fills_the_institution_creates_faculties_and_invitations));
        var (exit, output) = await InitAsync(database, ConfigPath("example.json"));

        exit.Should().Be(0, because: output);
        output.Should().NotContain("@");
        (await ScalarAsync<string>(database, "SELECT name FROM genesis.institution")).Should().Be("Universitatea Exemplu");
        (await ScalarAsync<string>(database, "SELECT array_to_string(student_email_domains, ',') FROM genesis.institution"))
            .Should().Be("stud.universitate.example");
        (await ScalarAsync<long>(database, "SELECT count(*) FROM genesis.faculty")).Should().Be(2);
        (await ScalarAsync<long>(database,
            "SELECT count(*) FROM genesis.user_invitation WHERE status = 'pending' AND invited_by IS NULL AND expires_at > now() + interval '29 days'"))
            .Should().Be(2);
        (await ScalarAsync<string>(database, "SELECT grants::text FROM genesis.user_invitation WHERE email = 'admin@universitate.example'"))
            .Should().Contain("\"admin\"");
        (await ScalarAsync<string>(database, "SELECT grants::text FROM genesis.user_invitation WHERE email = 'secretariat@universitate.example'"))
            .Should().Contain("general_secretariat");

        // one audit event per changed row: institution + 2 faculties + 2 invitations, all written by the system
        (await ScalarAsync<long>(database, "SELECT count(*) FROM genesis.audit_event")).Should().Be(5);
        (await ScalarAsync<long>(database,
            "SELECT count(*) FROM genesis.audit_event WHERE actor_kind = 'system' AND channel = 'system' AND context = 'system_job' AND actor_id IS NULL"))
            .Should().Be(5);
        (await ScalarAsync<long>(database, "SELECT count(*) FROM genesis.audit_event WHERE diff::text LIKE '%@%'")).Should().Be(0);

        // the design's action vocabulary: created rows are 'create', the filled institution row is 'update'
        (await ScalarAsync<string>(database, "SELECT string_agg(entity || ':' || action, ',' ORDER BY entity, action) FROM genesis.audit_event"))
            .Should().Be("faculty:create,faculty:create,institution:update,user_invitation:create,user_invitation:create");
    }

    [Fact]
    public async Task Second_run_with_the_same_file_changes_nothing()
    {
        await using var database = await fixture.CloneAsync(nameof(Second_run_with_the_same_file_changes_nothing));
        (await InitAsync(database, ConfigPath("example.json"))).Exit.Should().Be(0);
        var before = await SnapshotAsync(database);

        var (exit, output) = await InitAsync(database, ConfigPath("example.json"));

        exit.Should().Be(0, because: output);
        (await SnapshotAsync(database)).Should().Be(before);
    }

    [Fact]
    public async Task A_different_institution_is_refused_and_nothing_changes()
    {
        await using var database = await fixture.CloneAsync(nameof(A_different_institution_is_refused_and_nothing_changes));
        (await InitAsync(database, ConfigPath("example.json"))).Exit.Should().Be(0);
        var before = await SnapshotAsync(database);

        var otherName = WriteVariant(json => json.Replace("Universitatea Exemplu", "Altă Universitate", StringComparison.Ordinal));
        var otherDomains = WriteVariant(json => json
            .Replace("universitate.example", "alta.example", StringComparison.Ordinal));
        try
        {
            foreach (var file in new[] { otherName, otherDomains })
            {
                var (exit, output) = await InitAsync(database, file);
                exit.Should().Be(1, because: output);
                output.Should().Contain("UC-AD-01");
            }
        }
        finally
        {
            File.Delete(otherName);
            File.Delete(otherDomains);
        }

        (await SnapshotAsync(database)).Should().Be(before);
    }

    [Theory]
    [InlineData("admin@stud.universitate.example", "admin@universitate.example")]
    [InlineData("\"universitate.example\", \"stud.universitate.example\"", "\"Universitate.example\", \"stud.universitate.example\"")]
    [InlineData("admin@universitate.example", "admin@altundeva.example")]
    [InlineData("\"studentEmailDomains\": [\"stud.universitate.example\"]", "\"studentEmailDomains\": [\"stud.universitate.example\", \"altul.example\"]")]
    [InlineData("\"invitationValidDays\": 30", "\"invitationValidDays\": 30, \"extra\": 1")]
    [InlineData("\"timeZone\": \"GTB Standard Time\"", "\"timeZone\": \"Europe/Bucharest\"")]
    [InlineData("\"timeZone\": \"Not/AZone\"", "\"timeZone\": \"Europe/Bucharest\"")]
    public async Task An_invalid_file_exits_2_and_writes_nothing(string replacement, string original)
    {
        await using var database = await fixture.CloneAsync(nameof(An_invalid_file_exits_2_and_writes_nothing));
        var before = await SnapshotAsync(database);

        // the first column is the replacement; the case "admin on a student domain" swaps the staff address for a student one
        var file = WriteVariant(json => json.Contains(original, StringComparison.Ordinal)
            ? json.Replace(original, replacement, StringComparison.Ordinal)
            : json.Replace(replacement, original, StringComparison.Ordinal));
        try
        {
            var (exit, output) = await InitAsync(database, file);
            exit.Should().Be(2, because: output);
        }
        finally
        {
            File.Delete(file);
        }

        (await SnapshotAsync(database)).Should().Be(before);
    }

    [Fact]
    public async Task One_domain_shared_by_staff_and_students_exits_2_with_a_clear_message()
    {
        await using var database = await fixture.CloneAsync(nameof(One_domain_shared_by_staff_and_students_exits_2_with_a_clear_message));
        var before = await SnapshotAsync(database);
        var file = WriteVariant(json => json.Replace(
            "\"studentEmailDomains\": [\"stud.universitate.example\"]",
            "\"studentEmailDomains\": [\"stud.universitate.example\", \"universitate.example\"]",
            StringComparison.Ordinal));
        try
        {
            var (exit, output) = await InitAsync(database, file);
            exit.Should().Be(2, because: output);
            output.Should().Contain("one domain shared by staff and students is not supported");
        }
        finally
        {
            File.Delete(file);
        }

        (await SnapshotAsync(database)).Should().Be(before);
    }

    [Fact]
    public async Task Short_codes_are_stored_in_upper_case_so_a_re_run_in_lower_case_creates_no_second_faculty()
    {
        await using var database = await fixture.CloneAsync(nameof(Short_codes_are_stored_in_upper_case_so_a_re_run_in_lower_case_creates_no_second_faculty));
        var lower = WriteVariant(json => json.Replace("\"shortCode\": \"FI\"", "\"shortCode\": \"fi\"", StringComparison.Ordinal));
        try
        {
            (await InitAsync(database, lower)).Exit.Should().Be(0);
            (await InitAsync(database, ConfigPath("example.json"))).Exit.Should().Be(0);
            var (exit, output) = await InitAsync(database, lower);
            exit.Should().Be(0, because: output);
        }
        finally
        {
            File.Delete(lower);
        }

        (await ScalarAsync<string>(database, "SELECT string_agg(short_code, ',' ORDER BY short_code) FROM genesis.faculty")).Should().Be("FD,FI");
        await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(
            database, "INSERT INTO genesis.faculty (id, short_code, name, color) VALUES (gen_random_uuid(), 'fx', 'Lower', '#000000')"));
    }

    [Fact]
    public async Task A_re_run_reports_the_fields_it_leaves_unchanged()
    {
        await using var database = await fixture.CloneAsync(nameof(A_re_run_reports_the_fields_it_leaves_unchanged));
        (await InitAsync(database, ConfigPath("example.json"))).Exit.Should().Be(0);
        var before = await SnapshotAsync(database);

        var changed = WriteVariant(json => json
            .Replace("\"shortName\": \"UEX\"", "\"shortName\": \"UEX2\"", StringComparison.Ordinal)
            .Replace("Facultatea de Drept", "Facultatea de Științe Juridice", StringComparison.Ordinal));
        try
        {
            var (exit, output) = await InitAsync(database, changed);
            exit.Should().Be(0, because: output);
            output.Should().Contain("institution.shortName differs").And.Contain("faculty FD exists with a different name")
                .And.Contain("2 differences left unchanged");
        }
        finally
        {
            File.Delete(changed);
        }

        (await SnapshotAsync(database)).Should().Be(before);
        (await ScalarAsync<string>(database, "SELECT short_name FROM genesis.institution")).Should().Be("UEX");
    }

    [Theory]
    [InlineData("\"firstAdmin\": { \"email\": \"admin@universitate.example\", \"displayName\": \"Administrator Exemplu\" },", "")]
    [InlineData("\"timeZone\": \"Europe/Bucharest\",", "")]
    [InlineData("\"faculties\": [", "\"faculties\": [null, ")]
    [InlineData("\"studentEmailDomains\": [\"stud.universitate.example\"]", "\"studentEmailDomains\": [null]")]
    public async Task A_structurally_incomplete_file_exits_2_with_a_message_instead_of_crashing(string original, string replacement)
    {
        // A-WR-11: a missing required property or a null element used to surface as a NullReferenceException.
        await using var database = await fixture.CloneAsync(nameof(A_structurally_incomplete_file_exits_2_with_a_message_instead_of_crashing));
        var before = await SnapshotAsync(database);
        var file = WriteVariant(json =>
        {
            json.Should().Contain(original);
            return json.Replace(original, replacement, StringComparison.Ordinal);
        });
        try
        {
            var (exit, output) = await InitAsync(database, file);
            exit.Should().Be(2, because: output);
            output.Should().Contain("init: the file is not valid");
        }
        finally
        {
            File.Delete(file);
        }

        (await SnapshotAsync(database)).Should().Be(before);
    }

    [Fact]
    public async Task The_optional_logo_and_english_names_may_be_omitted()
    {
        await using var database = await fixture.CloneAsync(nameof(The_optional_logo_and_english_names_may_be_omitted));
        var file = WriteVariant(json => System.Text.RegularExpressions.Regex.Replace(
            json.Replace("\"logoUrl\": null,", string.Empty, StringComparison.Ordinal), "\"nameEn\": \"[^\"]*\", ", string.Empty));
        try
        {
            var (exit, output) = await InitAsync(database, file);
            exit.Should().Be(0, because: output);
        }
        finally
        {
            File.Delete(file);
        }

        (await ScalarAsync<long>(database, "SELECT count(*) FROM genesis.faculty WHERE name_en IS NULL")).Should().Be(2);
    }

    [Fact]
    public async Task A_missing_file_exits_2()
    {
        await using var database = await fixture.CloneAsync(nameof(A_missing_file_exits_2));
        (await InitAsync(database, Path.Combine(Path.GetTempPath(), "does-not-exist.json"))).Exit.Should().Be(2);
    }

    [Fact]
    public async Task A_second_institution_row_is_refused_by_the_check_on_the_fixed_id()
    {
        await using var database = await fixture.CloneAsync(nameof(A_second_institution_row_is_refused_by_the_check_on_the_fixed_id));
        await SqlHelpers.ExpectSqlStateAsync(
            () => ExecuteAsync(database,
                "INSERT INTO genesis.institution (id, name, short_name) VALUES ('00000000-0000-0000-0000-000000000002', 'Alta', 'A')"),
            "23514", "institution_single_row_ck");
    }

    [Fact]
    public async Task An_expired_invitation_without_an_account_is_replaced_by_a_fresh_one()
    {
        await using var database = await fixture.CloneAsync(nameof(An_expired_invitation_without_an_account_is_replaced_by_a_fresh_one));
        (await InitAsync(database, ConfigPath("example.json"))).Exit.Should().Be(0);
        await ExecuteAsync(database, "UPDATE genesis.user_invitation SET status = 'expired' WHERE email = 'admin@universitate.example'");

        var (exit, output) = await InitAsync(database, ConfigPath("example.json"));

        exit.Should().Be(0, because: output);
        (await ScalarAsync<long>(database, "SELECT count(*) FROM genesis.user_invitation WHERE email = 'admin@universitate.example'")).Should().Be(2);
        (await ScalarAsync<long>(database,
            "SELECT count(*) FROM genesis.user_invitation WHERE email = 'admin@universitate.example' AND status = 'pending'")).Should().Be(1);
    }

    [Fact]
    public async Task A_pending_invitation_past_its_deadline_is_closed_and_replaced()
    {
        await using var database = await fixture.CloneAsync(nameof(A_pending_invitation_past_its_deadline_is_closed_and_replaced));
        (await InitAsync(database, ConfigPath("example.json"))).Exit.Should().Be(0);
        await ExecuteAsync(database,
            "UPDATE genesis.user_invitation SET created_at = now() - interval '40 days', expires_at = now() - interval '10 days' WHERE email = 'secretariat@universitate.example'");

        (await InitAsync(database, ConfigPath("example.json"))).Exit.Should().Be(0);

        (await ScalarAsync<long>(database,
            "SELECT count(*) FROM genesis.user_invitation WHERE email = 'secretariat@universitate.example' AND status = 'expired'")).Should().Be(1);
        (await ScalarAsync<long>(database,
            "SELECT count(*) FROM genesis.user_invitation WHERE email = 'secretariat@universitate.example' AND status = 'pending'")).Should().Be(1);
    }

    [Fact]
    public async Task An_address_that_already_has_an_account_gets_no_invitation()
    {
        await using var database = await fixture.CloneAsync(nameof(An_address_that_already_has_an_account_gets_no_invitation));
        await ExecuteAsync(database,
            "INSERT INTO genesis.app_user (id, email, display_name) VALUES (gen_random_uuid(), 'admin@universitate.example', 'Administrator Exemplu')");

        (await InitAsync(database, ConfigPath("example.json"))).Exit.Should().Be(0);

        (await ScalarAsync<long>(database, "SELECT count(*) FROM genesis.user_invitation")).Should().Be(1);
    }

    [Fact]
    public async Task The_development_file_applies_cleanly()
    {
        await using var database = await fixture.CloneAsync(nameof(The_development_file_applies_cleanly));
        var (exit, output) = await InitAsync(database, ConfigPath("development.json"));

        exit.Should().Be(0, because: output);
        (await ScalarAsync<long>(database, "SELECT count(*) FROM genesis.faculty")).Should().Be(10);
        (await ScalarAsync<string>(database, "SELECT array_to_string(allowed_email_domains, ',') FROM genesis.institution"))
            .Should().Be("ura.example,stud.ura.example");
    }
}
