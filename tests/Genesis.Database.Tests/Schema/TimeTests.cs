using Genesis.Database.Tests.Infrastructure;
using Npgsql;

namespace Genesis.Database.Tests.Schema;

/// <summary>SRS-DAT-04: instants are stored as timestamptz, sessions run in UTC, local wall-clock times convert with the DST rules of Europe/Bucharest.</summary>
public sealed class TimeTests(PostgresFixture fixture) : IAsyncLifetime
{
    private TestDatabase _db = null!;

    public async ValueTask InitializeAsync() => _db = await fixture.CloneAsync(nameof(TimeTests));

    public async ValueTask DisposeAsync() => await _db.DisposeAsync();

    [Fact]
    public async Task No_column_of_the_application_schemas_is_a_timestamp_without_time_zone()
    {
        await using var connection = await _db.OpenAsync(DatabaseRoles.Migrator);
        await using var command = new NpgsqlCommand(
            """
            SELECT table_schema || '.' || table_name || '.' || column_name
            FROM information_schema.columns
            WHERE table_schema IN ('genesis', 'genesis_meta') AND data_type = 'timestamp without time zone'
            ORDER BY 1
            """,
            connection);
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var offenders = new List<string>();
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            offenders.Add(reader.GetString(0));
        }

        offenders.Should().BeEmpty();
    }

    [Fact]
    public async Task Instants_are_stored_as_timestamptz()
    {
        await using var connection = await _db.OpenAsync(DatabaseRoles.Migrator);
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM information_schema.columns WHERE table_schema = 'genesis' AND data_type = 'timestamp with time zone'",
            connection);
        ((long)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!).Should().BeGreaterThan(50);
    }

    [Theory]
    [InlineData(DatabaseRoles.Api)]
    [InlineData(DatabaseRoles.Worker)]
    [InlineData(DatabaseRoles.Migrator)]
    public async Task Application_roles_run_in_utc(string role)
    {
        await using var connection = await _db.OpenAsync(role);
        await using var command = new NpgsqlCommand("SHOW timezone", connection);
        ((string)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!).Should().Be("UTC");
    }

    [Theory]
    [InlineData("2026-10-20", "11:30", 8, 30)]
    [InlineData("2026-10-27", "11:30", 9, 30)]
    [InlineData("2027-03-30", "11:30", 8, 30)]
    public async Task Europe_Bucharest_local_times_convert_with_the_daylight_saving_rules(string date, string time, int utcHour, int utcMinute)
    {
        await using var connection = await _db.OpenAsync(DatabaseRoles.Api);
        await using var command = new NpgsqlCommand(
            "SELECT ($1::date + $2::time) AT TIME ZONE 'Europe/Bucharest'", connection);
        command.Parameters.Add(new NpgsqlParameter { Value = DateOnly.Parse(date, System.Globalization.CultureInfo.InvariantCulture) });
        command.Parameters.Add(new NpgsqlParameter { Value = TimeOnly.Parse(time, System.Globalization.CultureInfo.InvariantCulture) });
        var instant = (DateTime)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
        instant.ToUniversalTime().Should().Be(DateTime.Parse(date, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal).AddHours(utcHour).AddMinutes(utcMinute));
    }
}
