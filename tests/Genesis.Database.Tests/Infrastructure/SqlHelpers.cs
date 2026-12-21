using Npgsql;

namespace Genesis.Database.Tests.Infrastructure;

/// <summary>
/// Direct-SQL helpers: the tests bypass the application on purpose, so every commitment write takes the semester
/// lock itself, as the API does (ADR-0014).
/// </summary>
public static class SqlHelpers
{
    /// <summary>Namespace key of the two-key semester lock: 0x47454E53, "GENS".</summary>
    public const int SemesterLockNamespace = 1195724371;

    /// <summary>First statement of every direct-SQL commitment write: the transaction-level semester lock.</summary>
    public static async Task WithSemesterLockAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction, Guid semesterId)
    {
        await using var command = new NpgsqlCommand("SELECT pg_advisory_xact_lock(1195724371, hashtext('publish:' || $1::text))", connection, transaction);
        command.Parameters.Add(new NpgsqlParameter { Value = semesterId.ToString() });
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>Sets the transaction-local context the row-level-security policies read, with bound parameters.</summary>
    public static async Task SetContextAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction? transaction,
        Guid? userId = null,
        IEnumerable<Guid>? facultyIds = null,
        IEnumerable<string>? roles = null,
        string context = "user",
        Guid? proposalId = null,
        Guid? overrideId = null,
        Guid? runId = null)
    {
        var faculties = "{" + string.Join(',', facultyIds ?? []) + "}";
        var roleList = "{" + string.Join(',', roles ?? []) + "}";
        await using var command = new NpgsqlCommand(
            """
            SELECT set_config('genesis.user_id', $1, true), set_config('genesis.faculty_ids', $2, true),
                   set_config('genesis.roles', $3, true), set_config('genesis.context', $4, true),
                   set_config('genesis.proposal_id', $5, true), set_config('genesis.override_id', $6, true),
                   set_config('genesis.run_id', $7, true)
            """,
            connection,
            transaction);
        foreach (var value in new[]
                 {
                     userId?.ToString() ?? string.Empty, faculties, roleList, context,
                     proposalId?.ToString() ?? string.Empty, overrideId?.ToString() ?? string.Empty, runId?.ToString() ?? string.Empty,
                 })
        {
            command.Parameters.Add(new NpgsqlParameter { Value = value });
        }

        await command.ExecuteNonQueryAsync();
    }

    /// <summary>Runs the action and asserts it fails with the given SQLSTATE (and constraint name, when given).</summary>
    public static async Task<PostgresException> ExpectSqlStateAsync(Func<Task> action, string sqlState, string? constraint = null)
    {
        var exception = await Assert.ThrowsAnyAsync<PostgresException>(action);
        exception.SqlState.Should().Be(sqlState, because: exception.Message);
        if (constraint is not null)
        {
            exception.ConstraintName.Should().Be(constraint, because: exception.Message);
        }

        return exception;
    }

    public static DateTime At(int day, int hour, int minute) => new(2027, 3, day, hour, minute, 0, DateTimeKind.Utc);
}

/// <summary>A connection with one open transaction, rolled back on dispose unless <see cref="CommitAsync"/> was called.</summary>
public sealed class Session : IAsyncDisposable
{
    private int _savepoints;

    private Session(NpgsqlConnection connection, NpgsqlTransaction transaction)
    {
        Connection = connection;
        Transaction = transaction;
    }

    public NpgsqlConnection Connection { get; }

    public NpgsqlTransaction Transaction { get; }

    /// <summary>Wraps a connection and transaction owned by the caller; disposing the session disposes both.</summary>
    public static Session Wrap(NpgsqlConnection connection, NpgsqlTransaction transaction) => new(connection, transaction);

    public static async Task<Session> BeginAsync(TestDatabase database, string role)
    {
        var connection = await database.OpenAsync(role);
        return new Session(connection, await connection.BeginTransactionAsync());
    }

    public async Task<int> ExecAsync(string sql, params object?[] args)
    {
        await using var command = Command(sql, args);
        return await command.ExecuteNonQueryAsync();
    }

    public async Task<T> ScalarAsync<T>(string sql, params object?[] args)
    {
        await using var command = Command(sql, args);
        var value = await command.ExecuteScalarAsync();
        return value is null or DBNull ? default! : (T)value;
    }

    public async Task<List<object?[]>> RowsAsync(string sql, params object?[] args)
    {
        await using var command = Command(sql, args);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<object?[]>();
        while (await reader.ReadAsync())
        {
            var row = new object?[reader.FieldCount];
            for (var i = 0; i < row.Length; i++)
            {
                row[i] = await reader.IsDBNullAsync(i) ? null : reader.GetValue(i);
            }

            rows.Add(row);
        }

        return rows;
    }

    public Task LockAsync(Guid semesterId) => SqlHelpers.WithSemesterLockAsync(Connection, Transaction, semesterId);

    public Task SetContextAsync(
        Guid? userId = null,
        IEnumerable<Guid>? facultyIds = null,
        IEnumerable<string>? roles = null,
        string context = "user",
        Guid? proposalId = null,
        Guid? overrideId = null,
        Guid? runId = null) =>
        SqlHelpers.SetContextAsync(Connection, Transaction, userId, facultyIds, roles, context, proposalId, overrideId, runId);

    /// <summary>
    /// Runs the statement inside a savepoint, asserts it fails with the given SQLSTATE/constraint and rolls the savepoint
    /// back so the transaction stays usable.
    /// </summary>
    public async Task ExpectErrorAsync(string sqlState, string? constraint, string sql, params object?[] args)
    {
        var savepoint = $"sp_{++_savepoints}";
        await ExecAsync($"SAVEPOINT {savepoint}");
        await SqlHelpers.ExpectSqlStateAsync(() => ExecAsync(sql, args), sqlState, constraint);
        await ExecAsync($"ROLLBACK TO SAVEPOINT {savepoint}");
    }

    /// <summary>Same as <see cref="ExpectErrorAsync"/> for statements whose failure is any error (no state asserted).</summary>
    public async Task ExpectAnyErrorAsync(string sql, params object?[] args)
    {
        var savepoint = $"sp_{++_savepoints}";
        await ExecAsync($"SAVEPOINT {savepoint}");
        await Assert.ThrowsAnyAsync<PostgresException>(() => ExecAsync(sql, args));
        await ExecAsync($"ROLLBACK TO SAVEPOINT {savepoint}");
    }

    public Task CommitAsync() => Transaction.CommitAsync();

    public async ValueTask DisposeAsync()
    {
        await Transaction.DisposeAsync();
        await Connection.DisposeAsync();
    }

    private NpgsqlCommand Command(string sql, object?[] args)
    {
        var command = new NpgsqlCommand(sql, Connection, Transaction);
        foreach (var arg in args)
        {
            command.Parameters.Add(new NpgsqlParameter { Value = arg ?? DBNull.Value });
        }

        return command;
    }
}
