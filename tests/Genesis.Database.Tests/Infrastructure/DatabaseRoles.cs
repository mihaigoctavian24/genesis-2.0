using Npgsql;

namespace Genesis.Database.Tests.Infrastructure;

/// <summary>Role names used by the database tests and connection-string building.</summary>
public static class DatabaseRoles
{
    public const string Admin = "genesis_admin";
    public const string Migrator = "genesis_migrator";
    public const string Api = "genesis_api";
    public const string Worker = "genesis_worker";
    public const string Anon = "anon";
    public const string Authenticated = "authenticated";

    public static string ConnectionString(string host, int port, string database, string role, string password, bool pooling) =>
        new NpgsqlConnectionStringBuilder
        {
            Host = host,
            Port = port,
            Database = database,
            Username = role,
            Password = password,
            Pooling = pooling,
        }.ConnectionString;
}
