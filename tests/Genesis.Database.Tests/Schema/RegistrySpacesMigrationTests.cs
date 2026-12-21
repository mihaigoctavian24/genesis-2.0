using System.Globalization;
using Genesis.Database.Tests.Infrastructure;
using Genesis.Migrator;

namespace Genesis.Database.Tests.Schema;

/// <summary>
/// The RegistrySpaces migration (D-11, D-13): <c>room.events_only</c> defaults to false, and
/// <c>room_has_published_occurrences</c> answers from the published versions of every faculty and is executable by the
/// API role only.
/// </summary>
public sealed class RegistrySpacesMigrationTests(PostgresFixture fixture)
{
    private const string Function = "genesis.room_has_published_occurrences";

    private static async Task<bool> AskAsync(ScratchClone clone, string role, Guid room)
    {
        await using var s = await Session.BeginAsync(clone.Database, role);
        return await s.ScalarAsync<bool>($"SELECT {Function}($1)", room);
    }

    private static async Task<Guid> OccurrenceAsync(ScratchClone clone, Guid room, DateTime day, string status = "scheduled")
    {
        await using var s = await Session.BeginAsync(clone.Database, DatabaseRoles.Migrator);
        await s.LockAsync(clone.Data.OpenSemester);
        var series = await clone.Data.NewSeriesAsync(s);
        var id = await clone.Data.NewOccurrenceAsync(s, series, 3, day, day.AddMinutes(80), room);
        if (status != "scheduled")
        {
            await s.ExecAsync(
                "UPDATE session_occurrence SET status = $2, cancel_reason = CASE WHEN $2 = 'cancelled' THEN 'test' END WHERE id = $1", id, status);
        }

        await s.CommitAsync();
        return id;
    }

    private static async Task SetVersionAsync(ScratchClone clone, string status)
    {
        await using var s = await Session.BeginAsync(clone.Database, DatabaseRoles.Migrator);
        await s.ExecAsync(
            "UPDATE timetable_version SET status = $2, published_at = CASE WHEN $2 IN ('published', 'superseded') THEN now() END WHERE id = $1",
            clone.Data.Version1, status);
        await s.CommitAsync();
    }

    [Fact]
    public async Task SRS_SPA_02_events_only_exists_not_null_and_existing_rooms_read_false()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(SRS_SPA_02_events_only_exists_not_null_and_existing_rooms_read_false));
        await using var s = await Session.BeginAsync(clone.Database, DatabaseRoles.Migrator);

        (await s.ScalarAsync<long>(
            "SELECT count(*) FROM information_schema.columns WHERE table_schema = 'genesis' AND table_name = 'room' " +
            "AND column_name = 'events_only' AND is_nullable = 'NO' AND data_type = 'boolean' AND column_default = 'false'")).Should().Be(1);
        (await s.ScalarAsync<long>("SELECT count(*) FROM room WHERE events_only")).Should().Be(0);
        (await s.ScalarAsync<long>("SELECT count(*) FROM room")).Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task SRS_SPA_02_a_room_has_published_occurrences_only_for_a_published_version_from_today_on()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(SRS_SPA_02_a_room_has_published_occurrences_only_for_a_published_version_from_today_on));
        var room = clone.Data.Room1;
        var future = DateTime.UtcNow.Date.AddDays(30);
        await OccurrenceAsync(clone, room, future);

        // the scenario version is a draft
        (await AskAsync(clone, DatabaseRoles.Api, room)).Should().BeFalse();

        await SetVersionAsync(clone, "published");
        (await AskAsync(clone, DatabaseRoles.Api, room)).Should().BeTrue();
        (await AskAsync(clone, DatabaseRoles.Api, clone.Data.Room2)).Should().BeFalse();
        (await AskAsync(clone, DatabaseRoles.Api, Guid.CreateVersion7())).Should().BeFalse();

        await SetVersionAsync(clone, "superseded");
        (await AskAsync(clone, DatabaseRoles.Api, room)).Should().BeFalse();
    }

    [Fact]
    public async Task SRS_SPA_02_past_and_cancelled_occurrences_do_not_count_and_moved_and_provisional_ones_do()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(SRS_SPA_02_past_and_cancelled_occurrences_do_not_count_and_moved_and_provisional_ones_do));
        await SetVersionAsync(clone, "published");

        var past = clone.Data.Room1;
        await OccurrenceAsync(clone, past, DateTime.UtcNow.Date.AddDays(-30));
        (await AskAsync(clone, DatabaseRoles.Api, past)).Should().BeFalse();

        var cancelled = clone.Data.Room2;
        await OccurrenceAsync(clone, cancelled, DateTime.UtcNow.Date.AddDays(10), "cancelled");
        (await AskAsync(clone, DatabaseRoles.Api, cancelled)).Should().BeFalse();

        foreach (var status in new[] { "moved", "provisional" })
        {
            await using var s = await Session.BeginAsync(clone.Database, DatabaseRoles.Migrator);
            var room = await clone.Data.NewRoomAsync(s);
            await s.CommitAsync();
            await OccurrenceAsync(clone, room, DateTime.UtcNow.Date.AddDays(12), status);
            (await AskAsync(clone, DatabaseRoles.Api, room)).Should().BeTrue(status);
        }
    }

    [Fact]
    public async Task SRS_SPA_02_only_the_api_role_may_execute_the_function()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(SRS_SPA_02_only_the_api_role_may_execute_the_function));
        await using var s = await Session.BeginAsync(clone.Database, DatabaseRoles.Migrator);
        var function = $"{Function}(uuid)";

        (await s.ScalarAsync<bool>("SELECT has_function_privilege($1, $2, 'EXECUTE')", DatabaseRoles.Api, function)).Should().BeTrue();
        foreach (var role in new[] { DatabaseRoles.Worker, DatabaseRoles.Anon, DatabaseRoles.Authenticated })
        {
            (await s.ScalarAsync<bool>("SELECT has_function_privilege($1, $2, 'EXECUTE')", role, function)).Should().BeFalse(role);
        }

        (await s.ScalarAsync<long>(
            "SELECT count(*) FROM pg_proc p WHERE p.pronamespace = 'genesis'::regnamespace AND p.proname = 'room_has_published_occurrences' " +
            "AND NOT p.prosecdef AND p.provolatile = 's' AND p.proconfig @> ARRAY['search_path=genesis, pg_temp']")).Should().Be(1);

        await using var worker = await Session.BeginAsync(clone.Database, DatabaseRoles.Worker);
        await worker.ExpectErrorAsync("42501", null, $"SELECT {Function}($1)", clone.Data.Room1);
    }

    [Fact]
    public async Task SRS_SPA_02_the_migration_is_recorded_and_a_second_run_is_a_no_op()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(SRS_SPA_02_the_migration_is_recorded_and_a_second_run_is_a_no_op));
        var log = new StringWriter(CultureInfo.InvariantCulture);
        var exit = await MigratorApp.RunAsync(
            ["migrate", "--connection", clone.Database.ConnectionString(DatabaseRoles.Migrator)], environment: null, log, TestContext.Current.CancellationToken);

        exit.Should().Be(0, because: log.ToString());
        log.ToString().Should().Contain("No pending migrations.");
        await using var s = await Session.BeginAsync(clone.Database, DatabaseRoles.Migrator);
        (await s.ScalarAsync<long>(
            "SELECT count(*) FROM genesis_meta.\"__EFMigrationsHistory\" WHERE \"MigrationId\" = '20261228090000_RegistrySpaces'")).Should().Be(1);
    }
}
