using Genesis.Database.Tests.Infrastructure;
using Npgsql;

namespace Genesis.Database.Tests.Security;

/// <summary>SRS-NFR-SEC-03: least privilege per role. Each statement runs as the role the requirement names.</summary>
public sealed class RolePrivilegeTests(ScenarioFixture fixture) : IClassFixture<ScenarioFixture>
{
    [Theory]
    [InlineData(DatabaseRoles.Api)]
    [InlineData(DatabaseRoles.Worker)]
    [InlineData(DatabaseRoles.Migrator)]
    public async Task The_application_roles_are_neither_superuser_nor_bypassrls(string role)
    {
        await using var connection = await fixture.Database.OpenAsync(DatabaseRoles.Admin);
        await using var command = new NpgsqlCommand("SELECT rolsuper, rolbypassrls FROM pg_roles WHERE rolname = $1", connection);
        command.Parameters.Add(new NpgsqlParameter { Value = role });
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        (await reader.ReadAsync(TestContext.Current.CancellationToken)).Should().BeTrue();
        reader.GetBoolean(0).Should().BeFalse();
        reader.GetBoolean(1).Should().BeFalse();
    }

    [Theory]
    [InlineData("INSERT INTO commitment (id) VALUES ($1)")]
    [InlineData("UPDATE commitment SET title = 'x' WHERE id = $1")]
    [InlineData("DELETE FROM commitment WHERE id = $1")]
    public async Task The_worker_cannot_write_the_commitment_register(string statement)
    {
        await using var s = await fixture.BeginAsync(DatabaseRoles.Worker);
        await s.ExpectErrorAsync("42501", null, statement, Guid.CreateVersion7());
    }

    [Theory]
    [InlineData(DatabaseRoles.Api)]
    [InlineData(DatabaseRoles.Worker)]
    public async Task Nobody_but_the_owner_updates_or_deletes_the_audit_log(string role)
    {
        await using var s = await fixture.BeginAsync(role);
        await s.ExpectErrorAsync("42501", null, "UPDATE audit_event SET action = 'x' WHERE id = $1", Guid.CreateVersion7());
        await s.ExpectErrorAsync("42501", null, "DELETE FROM audit_event WHERE id = $1", Guid.CreateVersion7());
    }

    [Fact]
    public async Task Anon_reading_a_genesis_table_is_refused_at_the_schema()
    {
        await using var connection = new NpgsqlConnection(fixture.Postgres.SuperuserConnectionString(fixture.Database.Name));
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using (var setRole = new NpgsqlCommand("SET ROLE anon", connection))
        {
            await setRole.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        var failure = await SqlHelpers.ExpectSqlStateAsync(
            async () =>
            {
                await using var select = new NpgsqlCommand("SELECT count(*) FROM genesis.room", connection);
                await select.ExecuteScalarAsync();
            },
            "42501");
        failure.Message.Should().Contain("permission denied for schema genesis");
    }
}
