using Npgsql;

namespace Genesis.Api.Infrastructure.Persistence;

/// <summary>
/// The transaction-level locks of Identity: the admins lock serialises every change to the set of administrators, so two
/// concurrent requests cannot each remove "another" admin and leave none; the address lock serialises the work on one
/// e-mail address. Like <see cref="SemesterLock"/>, it lives here so the advisory-lock
/// statement is spelled in one place; only the exclusive transaction-level form is used.
/// </summary>
internal static class IdentityLock
{
    /// <summary>First key of the two-key advisory lock: 0x49444E54, "IDNT".</summary>
    public const int Namespace = 1229213268;

    /// <summary>Second key source for the admins lock.</summary>
    public const string AdminsKey = "identity:admins";

    private const string Sql = "SELECT pg_advisory_xact_lock($1, hashtext($2))";

    /// <summary>Prefix of the second key source for the lock on one e-mail address.</summary>
    public const string AddressKeyPrefix = "identity:address:";

    /// <summary>Takes the admins lock on the scope's transaction; waits are bounded by the scope's <c>lock_timeout</c>.</summary>
    public static Task AcquireAdminsAsync(IUnitOfWorkScope scope, CancellationToken ct) => AcquireAsync(scope, AdminsKey, ct);

    /// <summary>
    /// Takes the lock on one normalised e-mail address, which serialises the first sign-in of a student with the
    /// secretariat linking that address to a group, so a pending link is never written next to an account that is
    /// being created.
    /// </summary>
    public static Task AcquireAddressAsync(IUnitOfWorkScope scope, string email, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(email);
        return AcquireAsync(scope, AddressKeyPrefix + email, ct);
    }

    private static async Task AcquireAsync(IUnitOfWorkScope scope, string key, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        await using var command = new NpgsqlCommand(Sql, scope.Connection, scope.Transaction);
        command.Parameters.Add(new NpgsqlParameter { Value = Namespace });
        command.Parameters.Add(new NpgsqlParameter { Value = key });
        await command.ExecuteNonQueryAsync(ct);
    }
}
