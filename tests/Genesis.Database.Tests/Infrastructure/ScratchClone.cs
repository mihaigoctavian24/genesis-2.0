using Npgsql;

namespace Genesis.Database.Tests.Infrastructure;

/// <summary>
/// A private clone with the scenario data, for tests that change the schema's behaviour (disabled triggers, FORCE ROW LEVEL SECURITY)
/// or need real concurrent sessions. Dropped on dispose.
/// </summary>
public sealed class ScratchClone : IAsyncDisposable
{
    private ScratchClone(TestDatabase database, Scenario data)
    {
        Database = database;
        Data = data;
    }

    public TestDatabase Database { get; }

    public Scenario Data { get; }

    public static async Task<ScratchClone> CreateAsync(PostgresFixture fixture, string name, bool disableLockTriggers = false)
    {
        var database = await fixture.CloneAsync(name);
        var data = await ScenarioBuilder.BuildAsync(database);
        var clone = new ScratchClone(database, data);
        if (disableLockTriggers)
        {
            await clone.ExecuteAsOwnerAsync(
                "ALTER TABLE genesis.commitment DISABLE TRIGGER commitment_lock_ins",
                "ALTER TABLE genesis.commitment DISABLE TRIGGER commitment_lock_upd",
                "ALTER TABLE genesis.commitment DISABLE TRIGGER commitment_lock_del");
        }

        return clone;
    }

    public async Task ExecuteAsOwnerAsync(params string[] statements)
    {
        await using var connection = await Database.OpenAsync(DatabaseRoles.Migrator);
        foreach (var statement in statements)
        {
            await using var command = new NpgsqlCommand(statement, connection);
            await command.ExecuteNonQueryAsync();
        }
    }

    public ValueTask DisposeAsync() => Database.DisposeAsync();
}
