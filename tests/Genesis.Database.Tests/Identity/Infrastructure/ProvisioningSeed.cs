using Genesis.Database.Tests.Infrastructure;
using Npgsql;

namespace Genesis.Database.Tests.Identity.Infrastructure;

/// <summary>Direct-SQL seeding for provisioning tests: institution domains, invitations, teacher records and pending group links.</summary>
internal static class ProvisioningSeed
{
    public const string StaffDomain = "ura.example";
    public const string StudentDomain = "stud.ura.example";

    /// <summary>The time the test host's clock starts at.</summary>
    public static readonly DateTimeOffset Now = new(2027, 3, 1, 9, 0, 0, TimeSpan.Zero);

    public static Task InstitutionAsync(TestDatabase database) =>
        IdentitySeed.ExecAsync(
            database,
            "UPDATE genesis.institution SET allowed_email_domains = $1, student_email_domains = $2",
            new[] { StaffDomain, StudentDomain },
            new[] { StudentDomain });

    public static async Task<Guid> InvitationAsync(
        TestDatabase database,
        string email,
        string grantsJson,
        Guid? invitedBy,
        bool expired = false)
    {
        var id = Guid.CreateVersion7();
        var created = expired ? Now.AddYears(-2) : Now.AddDays(-1);
        var expires = expired ? Now.AddYears(-2).AddDays(14) : Now.AddYears(1);
        await IdentitySeed.ExecAsync(
            database,
            "INSERT INTO genesis.user_invitation (id, email, grants, invited_by, status, created_at, expires_at) VALUES ($1, $2, $3::text::jsonb, $4, 'pending', $5, $6)",
            id,
            email,
            grantsJson,
            invitedBy,
            created,
            expires);
        return id;
    }

    public static async Task<Guid> TeacherAsync(TestDatabase database, string email, Guid facultyId)
    {
        var id = Guid.CreateVersion7();
        await IdentitySeed.ExecAsync(
            database,
            "INSERT INTO genesis.teacher (id, full_name, email, primary_faculty_id, employment) VALUES ($1, 'Test Teacher', $2, $3, 'tenured')",
            id,
            email,
            facultyId);
        return id;
    }

    public static Task PendingAsync(TestDatabase database, string email, Guid groupId) =>
        IdentitySeed.ExecAsync(
            database,
            "INSERT INTO genesis.pending_student_membership (email, student_group_id) VALUES ($1, $2)",
            email,
            groupId);

    public static async Task<T?> ScalarAsync<T>(TestDatabase database, string sql, params object?[] args)
    {
        await using var connection = await database.OpenAsync(DatabaseRoles.Migrator);
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var arg in args)
        {
            command.Parameters.Add(new NpgsqlParameter { Value = arg ?? DBNull.Value });
        }

        var value = await command.ExecuteScalarAsync();
        return value is null or DBNull ? default : (T)value;
    }
}
