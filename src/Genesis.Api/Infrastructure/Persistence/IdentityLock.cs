using Npgsql;

namespace Genesis.Api.Infrastructure.Persistence;

/// <summary>
/// The transaction-level lock that serialises every change to the set of administrators, so two concurrent requests cannot
/// each remove "another" admin and leave none. Like <see cref="SemesterLock"/>, it lives here so the advisory-lock
/// statement is spelled in one place; only the exclusive transaction-level form is used.
/// </summary>
internal static class IdentityLock
{
    /// <summary>First key of the two-key advisory lock: 0x49444E54, "IDNT".</summary>
    public const int Namespace = 1229213268;

    /// <summary>Second key source for the admins lock.</summary>
    public const string AdminsKey = "identity:admins";

    private const string Sql = "SELECT pg_advisory_xact_lock($1, hashtext($2))";

    /// <summary>Takes the admins lock on the scope's transaction; waits are bounded by the scope's <c>lock_timeout</c>.</summary>
    public static async Task AcquireAdminsAsync(IUnitOfWorkScope scope, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        await using var command = new NpgsqlCommand(Sql, scope.Connection, scope.Transaction);
        command.Parameters.Add(new NpgsqlParameter { Value = Namespace });
        command.Parameters.Add(new NpgsqlParameter { Value = AdminsKey });
        await command.ExecuteNonQueryAsync(ct);
    }
}
