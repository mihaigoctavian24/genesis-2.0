using Genesis.Database.Tests.Infrastructure;
using Npgsql;

namespace Genesis.Database.Tests.Identity.Infrastructure;

/// <summary>Direct-SQL seeding of users, roles and memberships through the owner connection. Test assembly only.</summary>
internal static class IdentitySeed
{
    public static async Task<Guid> UserAsync(TestDatabase database, string status = "active", string? email = null, Guid? id = null)
    {
        var userId = id ?? Guid.CreateVersion7();
        await ExecAsync(
            database,
            "INSERT INTO genesis.app_user (id, email, display_name, status, deactivated_at) VALUES ($1, $2, 'Test User', $3, CASE WHEN $3 = 'deactivated' THEN now() END)",
            userId,
            email ?? $"user.{userId:N}@ura.example",
            status);
        return userId;
    }

    public static Task RoleAsync(TestDatabase database, Guid userId, string role, Guid? facultyId = null) =>
        ExecAsync(
            database,
            "INSERT INTO genesis.role_assignment (id, user_id, role, faculty_id) VALUES ($1, $2, $3, $4)",
            Guid.CreateVersion7(),
            userId,
            role,
            facultyId);

    public static Task RemoveRolesAsync(TestDatabase database, Guid userId) =>
        ExecAsync(database, "DELETE FROM genesis.role_assignment WHERE user_id = $1", userId);

    public static Task MembershipAsync(TestDatabase database, Guid userId, Guid groupId) =>
        ExecAsync(database, "INSERT INTO genesis.student_membership (user_id, student_group_id) VALUES ($1, $2)", userId, groupId);

    public static async Task ExecAsync(TestDatabase database, string sql, params object?[] args)
    {
        await using var connection = await database.OpenAsync(DatabaseRoles.Migrator);
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var arg in args)
        {
            command.Parameters.Add(new NpgsqlParameter { Value = arg ?? DBNull.Value });
        }

        await command.ExecuteNonQueryAsync();
    }
}
