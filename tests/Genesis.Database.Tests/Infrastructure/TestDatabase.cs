using Npgsql;

namespace Genesis.Database.Tests.Infrastructure;

/// <summary>A database cloned from the migrated template; dropped on dispose.</summary>
public sealed class TestDatabase : IAsyncDisposable
{
    private readonly PostgresFixture _fixture;

    internal TestDatabase(PostgresFixture fixture, string name)
    {
        _fixture = fixture;
        Name = name;
    }

    public string Name { get; }

    public string ConnectionString(string role) => _fixture.ConnectionStringFor(Name, role);

    /// <summary>Opens a connection as the given role.</summary>
    public async Task<NpgsqlConnection> OpenAsync(string role)
    {
        var connection = new NpgsqlConnection(ConnectionString(role));
        await connection.OpenAsync();
        return connection;
    }

    public async ValueTask DisposeAsync()
    {
        // DROP DATABASE ... WITH (FORCE) terminates every session of the database, including those of genesis_api,
        // genesis_worker and genesis_migrator. The non-superuser admin may only terminate its own sessions (it is not a
        // member of those roles nor of pg_signal_backend), so a session still closing on the server side made the drop
        // fail with 42501. The container superuser may terminate any session, so the drop runs as that role.
        // 55006 (database in use) can still occur when a pooled client reconnects between the termination and the drop;
        // two further attempts cover that window.
        const int attempts = 3;
        for (var attempt = 1; ; attempt++)
        {
            NpgsqlConnection.ClearAllPools();
            try
            {
                await using var superuser = new NpgsqlConnection(_fixture.SuperuserConnectionString("postgres"));
                await superuser.OpenAsync();
                await using var command = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{Name}\" WITH (FORCE)", superuser);
                await command.ExecuteNonQueryAsync();
                return;
            }
            catch (PostgresException error) when (attempt < attempts && error.SqlState == "55006")
            {
                await Task.Delay(TimeSpan.FromMilliseconds(250));
            }
        }
    }
}
