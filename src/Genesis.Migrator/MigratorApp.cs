using Genesis.Migrator.Commands;

namespace Genesis.Migrator;

/// <summary>Entry point of the migrator: <c>bootstrap</c>, <c>migrate</c>, <c>init</c> and <c>verify</c>. Exit codes: 0 success, 1 failure, 2 usage.</summary>
public static class MigratorApp
{
    private const string ConnectionVariable = "GENESIS_DB_CONNECTION";

    private const string Usage = """
        Usage: genesis-migrator <command> [--connection <connection string>] [--file <init file>]
          bootstrap   create roles, schemas and extensions (administrative role)
          migrate     apply pending migrations (genesis_migrator role)
          init        fill the institution, faculties and first invitations from --file (genesis_migrator role)
          verify      check the security invariants of the database (exit 1 on any violation)
        The connection string can also come from the GENESIS_DB_CONNECTION environment variable.
        """;

    public static Task<int> RunAsync(string[] args, TextWriter? output = null, CancellationToken ct = default) =>
        RunAsync(args, environment: null, output, ct);

    public static async Task<int> RunAsync(
        string[] args,
        IReadOnlyDictionary<string, string>? environment,
        TextWriter? output = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(args);
        output ??= Console.Out;

        string? Env(string key) =>
            environment is not null && environment.TryGetValue(key, out var value)
                ? value
                : Environment.GetEnvironmentVariable(key);

        var verb = args.Length > 0 ? args[0] : null;
        if (verb is not ("bootstrap" or "migrate" or "init" or "verify"))
        {
            output.WriteLine(Usage);
            return 2;
        }

        string? connection = null;
        string? file = null;
        for (var i = 1; i < args.Length; i++)
        {
            if (args[i] == "--connection" && i + 1 < args.Length)
            {
                connection = args[++i];
            }
            else if (args[i] == "--file" && verb == "init" && i + 1 < args.Length)
            {
                file = args[++i];
            }
            else
            {
                output.WriteLine(Usage);
                return 2;
            }
        }

        if (verb == "init" && string.IsNullOrWhiteSpace(file))
        {
            output.WriteLine("init needs --file <path>.");
            return 2;
        }

        connection ??= Env(ConnectionVariable);
        if (string.IsNullOrWhiteSpace(connection))
        {
            output.WriteLine($"Missing connection string (--connection or {ConnectionVariable}).");
            return 2;
        }

        try
        {
            return verb switch
            {
                "bootstrap" => await BootstrapCommand.RunAsync(connection, Env, output, ct),
                "migrate" => await MigrateCommand.RunAsync(connection, output, ct),
                "init" => await InitCommand.RunAsync(connection, file!, output, ct),
                _ => await VerifyCommand.RunAsync(connection, output, ct),
            };
        }
        catch (Exception ex) when (ex is Npgsql.NpgsqlException or InvalidOperationException or Microsoft.EntityFrameworkCore.DbUpdateException)
        {
            // Only the message: connection strings and passwords never reach the output.
            output.WriteLine($"{verb} failed: {ex.GetType().Name}: {ex.Message}");
            return 1;
        }
    }
}
