using System.Text.Json;
using Npgsql;
using NpgsqlTypes;

namespace Genesis.Migrator.Init;

/// <summary>
/// Applies an installation file in one transaction as the migrator role: fills the institution row, creates the
/// faculties and the invitations of the first accounts. A second run with the same file changes nothing; a file that
/// names another institution is refused. No call leaves the database.
/// </summary>
internal static class InitRunner
{
    private const string InstitutionId = "00000000-0000-0000-0000-000000000001";

    private static readonly string[] InstitutionFields =
        ["name", "short_name", "logo_url", "time_zone", "default_language", "allowed_email_domains", "student_email_domains"];

    public static async Task<int> RunAsync(string connectionString, InitConfig config, TextWriter output, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        var current = await ReadInstitutionAsync(connection, transaction, ct);
        var placeholder = current.AllowedEmailDomains.Length == 0;
        var institution = config.Institution;

        var institutionUpdated = false;
        var differences = 0;
        if (placeholder)
        {
            await UpdateInstitutionAsync(connection, transaction, institution, ct);
            await AuditAsync(connection, transaction, "institution", Guid.Parse(InstitutionId), "update", null,
                new { fields = InstitutionFields }, ct);
            institutionUpdated = true;
        }
        else if (!string.Equals(current.Name, institution.Name, StringComparison.Ordinal)
                 || !current.AllowedEmailDomains.Order(StringComparer.Ordinal).SequenceEqual(institution.AllowedEmailDomains.Order(StringComparer.Ordinal), StringComparer.Ordinal))
        {
            await transaction.RollbackAsync(ct);
            output.WriteLine("init refused: the database already holds another institution identity (UC-AD-01 3a). Nothing was changed.");
            return 1;
        }
        else
        {
            // Same identity: an existing institution is never rewritten, but fields that differ from the file are reported.
            foreach (var field in current.DifferingFields(institution))
            {
                differences++;
                output.WriteLine($"init: institution.{field} differs from the stored value and was left unchanged.");
            }
        }

        var facultiesCreated = 0;
        foreach (var faculty in config.Faculties)
        {
            var id = Guid.CreateVersion7();
            await using var insert = new NpgsqlCommand(
                """
                INSERT INTO genesis.faculty (id, short_code, name, name_en, color)
                VALUES (@id, @code, @name, @name_en, @color)
                ON CONFLICT (short_code) DO NOTHING
                RETURNING id
                """, connection, transaction);
            insert.Parameters.AddWithValue("id", id);
            insert.Parameters.AddWithValue("code", faculty.ShortCode);
            insert.Parameters.AddWithValue("name", faculty.Name);
            insert.Parameters.AddWithValue("name_en", (object?)faculty.NameEn ?? DBNull.Value);
            insert.Parameters.AddWithValue("color", faculty.Color);
            if (await insert.ExecuteScalarAsync(ct) is Guid created)
            {
                facultiesCreated++;
                await AuditAsync(connection, transaction, "faculty", created, "create", created, new { shortCode = faculty.ShortCode }, ct);
            }
            else
            {
                foreach (var field in await FacultyDifferencesAsync(connection, transaction, faculty, ct))
                {
                    differences++;
                    output.WriteLine($"init: faculty {faculty.ShortCode} exists with a different {field}; it was left unchanged.");
                }
            }
        }

        var invitations = 0;
        invitations += await InviteAsync(connection, transaction, config.FirstAdmin.Email, "admin", config.InvitationValidDays, ct);
        invitations += await InviteAsync(connection, transaction, config.FirstGeneralSecretariat.Email, "general_secretariat", config.InvitationValidDays, ct);

        await transaction.CommitAsync(ct);
        output.WriteLine(
            $"init completed: institution {(institutionUpdated ? "updated" : "unchanged")}, {facultiesCreated} faculties created, {invitations} invitations created"
            + (differences > 0 ? $", {differences} differences left unchanged." : "."));
        return 0;
    }

    private static async Task<StoredInstitution> ReadInstitutionAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(
            """
            SELECT name, allowed_email_domains, short_name, logo_url, time_zone, default_language, student_email_domains
            FROM genesis.institution WHERE id = @id FOR UPDATE
            """, connection, transaction);
        command.Parameters.AddWithValue("id", Guid.Parse(InstitutionId));
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
        {
            throw new InvalidOperationException("The institution row is missing; run migrate first.");
        }

        return new StoredInstitution(
            reader.GetString(0),
            reader.GetFieldValue<string[]>(1),
            reader.GetString(2),
            await reader.IsDBNullAsync(3, ct) ? null : reader.GetString(3),
            reader.GetString(4),
            reader.GetString(5),
            reader.GetFieldValue<string[]>(6));
    }

    /// <summary>Names of the fields of an existing faculty that differ from the file; values are not printed.</summary>
    private static async Task<List<string>> FacultyDifferencesAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, FacultyConfig faculty, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(
            "SELECT name, name_en, color FROM genesis.faculty WHERE short_code = @code", connection, transaction);
        command.Parameters.AddWithValue("code", faculty.ShortCode);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var fields = new List<string>();
        if (!await reader.ReadAsync(ct))
        {
            return fields;
        }

        if (!string.Equals(reader.GetString(0), faculty.Name, StringComparison.Ordinal))
        {
            fields.Add("name");
        }

        if (!string.Equals(await reader.IsDBNullAsync(1, ct) ? null : reader.GetString(1), faculty.NameEn, StringComparison.Ordinal))
        {
            fields.Add("nameEn");
        }

        if (!string.Equals(reader.GetString(2), faculty.Color, StringComparison.OrdinalIgnoreCase))
        {
            fields.Add("color");
        }

        return fields;
    }

    private sealed record StoredInstitution(
        string Name,
        string[] AllowedEmailDomains,
        string ShortName,
        string? LogoUrl,
        string TimeZone,
        string DefaultLanguage,
        string[] StudentEmailDomains)
    {
        public IEnumerable<string> DifferingFields(InstitutionConfig file)
        {
            if (!string.Equals(ShortName, file.ShortName, StringComparison.Ordinal))
            {
                yield return "shortName";
            }

            if (!string.Equals(LogoUrl, file.LogoUrl, StringComparison.Ordinal))
            {
                yield return "logoUrl";
            }

            if (!string.Equals(TimeZone, file.TimeZone, StringComparison.Ordinal))
            {
                yield return "timeZone";
            }

            if (!string.Equals(DefaultLanguage, file.DefaultLanguage, StringComparison.Ordinal))
            {
                yield return "defaultLanguage";
            }

            if (!StudentEmailDomains.Order(StringComparer.Ordinal).SequenceEqual(file.StudentEmailDomains.Order(StringComparer.Ordinal), StringComparer.Ordinal))
            {
                yield return "studentEmailDomains";
            }
        }
    }

    private static async Task UpdateInstitutionAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, InstitutionConfig institution, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(
            """
            UPDATE genesis.institution
            SET name = @name, short_name = @short_name, logo_url = @logo_url, time_zone = @time_zone,
                default_language = @language, allowed_email_domains = @allowed, student_email_domains = @students
            WHERE id = @id
            """, connection, transaction);
        command.Parameters.AddWithValue("id", Guid.Parse(InstitutionId));
        command.Parameters.AddWithValue("name", institution.Name);
        command.Parameters.AddWithValue("short_name", institution.ShortName);
        command.Parameters.AddWithValue("logo_url", (object?)institution.LogoUrl ?? DBNull.Value);
        command.Parameters.AddWithValue("time_zone", institution.TimeZone);
        command.Parameters.AddWithValue("language", institution.DefaultLanguage);
        command.Parameters.AddWithValue("allowed", institution.AllowedEmailDomains.ToArray());
        command.Parameters.AddWithValue("students", institution.StudentEmailDomains.ToArray());
        await command.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Creates a pending invitation unless one is pending or the address already has an account. Returns 1 when a row was written.</summary>
    private static async Task<int> InviteAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, string email, string role, int validDays, CancellationToken ct)
    {
        await using (var account = new NpgsqlCommand(
            "SELECT EXISTS (SELECT 1 FROM genesis.app_user WHERE lower(email) = @email)", connection, transaction))
        {
            account.Parameters.AddWithValue("email", email);
            if ((bool)(await account.ExecuteScalarAsync(ct))!)
            {
                return 0;
            }
        }

        // A pending invitation past its deadline no longer counts: close it so that a fresh one can be issued.
        await using (var expire = new NpgsqlCommand(
            "UPDATE genesis.user_invitation SET status = 'expired' WHERE email = @email AND status = 'pending' AND expires_at <= now() RETURNING id",
            connection, transaction))
        {
            expire.Parameters.AddWithValue("email", email);
            if (await expire.ExecuteScalarAsync(ct) is Guid expiredId)
            {
                await AuditAsync(connection, transaction, "user_invitation", expiredId, "update", null, new { status = "expired" }, ct);
            }
        }

        var id = Guid.CreateVersion7();
        await using var insert = new NpgsqlCommand(
            """
            INSERT INTO genesis.user_invitation (id, email, grants, invited_by, status, expires_at)
            SELECT @id, @email, @grants, NULL, 'pending', now() + make_interval(days => @days)
            WHERE NOT EXISTS (SELECT 1 FROM genesis.user_invitation WHERE email = @email AND status = 'pending')
            RETURNING id
            """, connection, transaction);
        insert.Parameters.AddWithValue("id", id);
        insert.Parameters.AddWithValue("email", email);
        insert.Parameters.Add(new NpgsqlParameter("grants", NpgsqlDbType.Jsonb)
        {
            Value = JsonSerializer.Serialize(new[] { new { role } }),
        });
        insert.Parameters.AddWithValue("days", validDays);
        if (await insert.ExecuteScalarAsync(ct) is not Guid created)
        {
            return 0;
        }

        // The diff holds the invitation grants only: e-mail addresses are personal data.
        await AuditAsync(connection, transaction, "user_invitation", created, "create", null, new { grants = new[] { role } }, ct);
        return 1;
    }

    private static async Task AuditAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, string entity, Guid entityId, string action, Guid? facultyId, object diff, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(
            """
            INSERT INTO genesis.audit_event (id, actor_id, actor_kind, context, channel, entity, entity_id, action, diff, faculty_id)
            VALUES (@id, NULL, 'system', 'system_job', 'system', @entity, @entity_id, @action, @diff, @faculty_id)
            """, connection, transaction);
        command.Parameters.AddWithValue("id", Guid.CreateVersion7());
        command.Parameters.AddWithValue("entity", entity);
        command.Parameters.AddWithValue("entity_id", entityId);
        command.Parameters.AddWithValue("action", action);
        command.Parameters.Add(new NpgsqlParameter("diff", NpgsqlDbType.Jsonb) { Value = JsonSerializer.Serialize(diff) });
        command.Parameters.AddWithValue("faculty_id", (object?)facultyId ?? DBNull.Value);
        await command.ExecuteNonQueryAsync(ct);
    }
}
