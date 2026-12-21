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
        // A session of the test's own role can still be closing when the drop starts; WITH (FORCE) then cannot terminate it
        // (42501) or finds it in use (55006). The session is gone moments later, so the drop is retried briefly.
        const int attempts = 20;
        for (var attempt = 1; ; attempt++)
        {
            NpgsqlConnection.ClearAllPools();
            try
            {
                await using var admin = new NpgsqlConnection(_fixture.AdminConnectionString);
                await admin.OpenAsync();
                await using var command = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{Name}\" WITH (FORCE)", admin);
                await command.ExecuteNonQueryAsync();
                return;
            }
            catch (PostgresException error) when (attempt < attempts && error.SqlState is "42501" or "55006")
            {
                await Task.Delay(TimeSpan.FromMilliseconds(250));
            }
        }
    }
}
