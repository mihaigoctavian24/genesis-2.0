using System.Globalization;
using Npgsql;

namespace Genesis.Api.Infrastructure.Persistence;

/// <summary>
/// The transaction-level semester lock (ADR-0014): the one place that knows its namespace and key formula. The ledger's
/// unit of work and every other semester-scoped writer take it through here, so all of them serialise on the same key.
/// Only the exclusive mode is used: the database trigger refuses the shared mode.
/// </summary>
internal static class SemesterLock
{
    /// <summary>First key of the two-key advisory lock: 0x47454E53, "GENS".</summary>
    public const int Namespace = 1195724371;

    /// <summary>The statement; parameter 1 is <see cref="Namespace"/>, parameter 2 is <see cref="Key"/>.</summary>
    public const string Sql = "SELECT pg_advisory_xact_lock($1, hashtext($2))";

    public static string Key(Guid semesterId) => "publish:" + semesterId.ToString("D", CultureInfo.InvariantCulture);

    /// <summary>Adds the lock statement for <paramref name="semesterId"/> to <paramref name="batch"/>, with bound parameters.</summary>
    public static void AddTo(NpgsqlBatch batch, Guid semesterId)
    {
        ArgumentNullException.ThrowIfNull(batch);
        var command = new NpgsqlBatchCommand(Sql);
        command.Parameters.Add(new NpgsqlParameter { Value = Namespace });
        command.Parameters.Add(new NpgsqlParameter { Value = Key(semesterId) });
        batch.BatchCommands.Add(command);
    }

    /// <summary>Takes the lock on the scope's transaction; waits are bounded by the scope's <c>lock_timeout</c> (SQLSTATE 55P03).</summary>
    public static async Task AcquireAsync(IUnitOfWorkScope scope, Guid semesterId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        await using var command = new NpgsqlCommand(Sql, scope.Connection, scope.Transaction);
        command.Parameters.Add(new NpgsqlParameter { Value = Namespace });
        command.Parameters.Add(new NpgsqlParameter { Value = Key(semesterId) });
        await command.ExecuteNonQueryAsync(ct);
    }
}
