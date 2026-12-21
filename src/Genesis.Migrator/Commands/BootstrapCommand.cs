using Genesis.Migrator.Persistence;
using Npgsql;

namespace Genesis.Migrator.Commands;

internal static class BootstrapCommand
{
    private static readonly (string Role, string Variable)[] Passwords =
    [
        ("genesis_migrator", "GENESIS_MIGRATOR_PASSWORD"),
        ("genesis_api", "GENESIS_API_PASSWORD"),
        ("genesis_worker", "GENESIS_WORKER_PASSWORD"),
    ];

    public static async Task<int> RunAsync(
        string connectionString,
        Func<string, string?> environment,
        TextWriter output,
        CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);

        await using (var transaction = await connection.BeginTransactionAsync(ct))
        {
            var script = EmbeddedSql.Read("Genesis.Migrator.Bootstrap.bootstrap.sql");
            await using var command = new NpgsqlCommand(script, connection, transaction);
            await command.ExecuteNonQueryAsync(ct);
            await transaction.CommitAsync(ct);
        }

        output.WriteLine("Bootstrap completed.");

        foreach (var (role, variable) in Passwords)
        {
            var password = environment(variable);
            if (string.IsNullOrEmpty(password))
            {
                continue;
            }

            // Utility statements take no bind parameters: format() quotes the identifier and literal server-side.
            string statement;
            await using (var build = new NpgsqlCommand("SELECT format('ALTER ROLE %I PASSWORD %L', $1, $2)", connection))
            {
                build.Parameters.AddWithValue(role);
                build.Parameters.AddWithValue(password);
                statement = (string)(await build.ExecuteScalarAsync(ct))!;
            }

            await using var apply = new NpgsqlCommand(statement, connection);
            await apply.ExecuteNonQueryAsync(ct);
            output.WriteLine($"Password set for {role}.");
        }

        return 0;
    }
}
