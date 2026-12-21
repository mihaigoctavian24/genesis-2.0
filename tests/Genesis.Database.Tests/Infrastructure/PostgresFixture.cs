using System.Globalization;
using System.Security.Cryptography;
using Genesis.Migrator;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Genesis.Database.Tests.Infrastructure;

/// <summary>
/// One PostgreSQL container per test run. The template database is built by the real migrator (bootstrap, then
/// migrate) with an administrative role that is NOT a superuser, as on Supabase; every test class clones it.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private const string DefaultImage = "postgres:17@sha256:1b1eb5b6a5814539681da4115da7c68dba070af277f94e0a771b05d3b2ff4b3a";
    private const string TemplateName = "genesis_template";

    private readonly Dictionary<string, string> _passwords = new()
    {
        [DatabaseRoles.Admin] = RandomPassword(),
        [DatabaseRoles.Migrator] = RandomPassword(),
        [DatabaseRoles.Api] = RandomPassword(),
        [DatabaseRoles.Worker] = RandomPassword(),
    };

    private PostgreSqlContainer? _container;
    private string _host = string.Empty;
    private int _port;
    private int _sequence;

    public string AdminConnectionString => ConnectionStringFor("postgres", DatabaseRoles.Admin);

    public string ImageName { get; private set; } = DefaultImage;

    /// <summary>Connection as the container superuser, used where a test must SET ROLE to a NOLOGIN role.</summary>
    public string SuperuserConnectionString(string database) =>
        new NpgsqlConnectionStringBuilder(_container!.GetConnectionString()) { Database = database, Pooling = false }.ConnectionString;

    /// <summary>Runs a command inside the container (for example pg_dump) and returns its exit code and output.</summary>
    public async Task<(long ExitCode, string Stdout, string Stderr)> ExecInContainerAsync(params string[] command)
    {
        var result = await _container!.ExecAsync(command);
        return (result.ExitCode ?? -1, result.Stdout, result.Stderr);
    }

    public string PasswordFor(string role) => _passwords[role];

    public string ConnectionStringFor(string database, string role) =>
        DatabaseRoles.ConnectionString(_host, _port, database, role, _passwords[role], pooling: database != TemplateName);

    public async ValueTask InitializeAsync()
    {
        ImageName = Environment.GetEnvironmentVariable("GENESIS_TEST_PG_IMAGE") is { Length: > 0 } image ? image : DefaultImage;
        _container = new PostgreSqlBuilder(ImageName)
            .WithPassword(RandomPassword())
            .Build();
        await _container.StartAsync();
        _host = _container.Hostname;
        _port = _container.GetMappedPublicPort(5432);

        // Container superuser: create the non-superuser administrative role and the simulated Supabase roles once.
        await using (var superuser = new NpgsqlConnection(_container.GetConnectionString()))
        {
            await superuser.OpenAsync();
            await ExecuteAsync(superuser, $"CREATE ROLE {DatabaseRoles.Admin} LOGIN CREATEROLE CREATEDB NOSUPERUSER PASSWORD {Literal(_passwords[DatabaseRoles.Admin])}");
            foreach (var role in new[] { DatabaseRoles.Anon, DatabaseRoles.Authenticated, "service_role" })
            {
                await ExecuteAsync(superuser, $"CREATE ROLE {role} NOLOGIN");
            }

            await ExecuteAsync(superuser, $"CREATE DATABASE {TemplateName} OWNER {DatabaseRoles.Admin}");
            await ExecuteAsync(superuser, $"GRANT CREATE ON DATABASE {TemplateName} TO {DatabaseRoles.Admin}");
        }

        var environment = new Dictionary<string, string>
        {
            ["GENESIS_MIGRATOR_PASSWORD"] = _passwords[DatabaseRoles.Migrator],
            ["GENESIS_API_PASSWORD"] = _passwords[DatabaseRoles.Api],
            ["GENESIS_WORKER_PASSWORD"] = _passwords[DatabaseRoles.Worker],
        };

        var log = new StringWriter(CultureInfo.InvariantCulture);
        var bootstrap = await MigratorApp.RunAsync(
            ["bootstrap", "--connection", ConnectionStringFor(TemplateName, DatabaseRoles.Admin)], environment, log);
        if (bootstrap != 0)
        {
            throw new InvalidOperationException($"bootstrap failed ({bootstrap}): {log}");
        }

        var migrate = await MigratorApp.RunAsync(
            ["migrate", "--connection", ConnectionStringFor(TemplateName, DatabaseRoles.Migrator)], environment: null, log);
        if (migrate != 0)
        {
            throw new InvalidOperationException($"migrate failed ({migrate}): {log}");
        }

        // A pooled connection to the template would block CREATE DATABASE ... TEMPLATE.
        NpgsqlConnection.ClearAllPools();
    }

    /// <summary>Clones the migrated template into a new database named after <paramref name="name"/>.</summary>
    public async Task<TestDatabase> CloneAsync(string name)
    {
        var database = $"t_{Sanitize(name)}_{Interlocked.Increment(ref _sequence)}".ToLowerInvariant();
        if (database.Length > 63)
        {
            database = database[^63..];
        }

        NpgsqlConnection.ClearAllPools();
        await using var admin = new NpgsqlConnection(AdminConnectionString);
        await admin.OpenAsync();
        await ExecuteAsync(admin, $"CREATE DATABASE \"{database}\" TEMPLATE {TemplateName}");
        return new TestDatabase(this, database);
    }

    public async ValueTask DisposeAsync()
    {
        NpgsqlConnection.ClearAllPools();
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }

    private static string RandomPassword() => Convert.ToHexString(RandomNumberGenerator.GetBytes(24));

    private static string Literal(string value) => "'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";

    private static string Sanitize(string name) =>
        new(name.Select(c => char.IsAsciiLetterOrDigit(c) ? c : '_').ToArray());

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
