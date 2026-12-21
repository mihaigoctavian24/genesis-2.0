using Genesis.Database.Tests.Infrastructure;
using Npgsql;

namespace Genesis.Database.Tests.Schema;

/// <summary>
/// The CalendarReviewHardening migration (D-21): a delivery period used by a course offering cannot lose weeks, and the
/// rule holds against a concurrent offering writer. Without the triggers, an offering inserted while a week-mask change
/// ran its in-use check took only FOR KEY SHARE on the period, so both transactions committed and the offering pointed
/// at a shrunk period. Now the writer and the change serialise on the period row in either order.
/// </summary>
public sealed class CalendarReviewHardeningMigrationTests(PostgresFixture fixture)
{
    private const long WeeksEightToFourteen = 0x3F80;
    private const long WeeksEightToThirteen = 0x1F80;

    private static readonly string[] FacultySecretariat = ["faculty_secretariat"];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<Guid> AddSparePeriodAsync(ScratchClone clone)
    {
        var spare = Guid.CreateVersion7();
        await using var owner = await Session.BeginAsync(clone.Database, DatabaseRoles.Migrator);
        await owner.ExecAsync(
            "INSERT INTO delivery_period (id, semester_id, code, label, first_week, last_week, week_mask, is_default) VALUES ($1, $2, 'M2', 'Module two', 8, 14, $3, false)",
            spare, clone.Data.OpenSemester, WeeksEightToFourteen);
        await owner.CommitAsync();
        return spare;
    }

    // A new course (an offering is unique per course and semester) and its offering on the period, in one statement.
    private static Task<int> InsertOfferingAsync(Session session, Scenario sc, Guid period) =>
        session.ExecAsync(
            "WITH c AS (INSERT INTO course (id, owner_program_id, code, name, study_year, semester_no, ects, nominal_weekly_hours) " +
            "           VALUES ($1, $3, 'C' || left(replace($1::text, '-', ''), 8), 'Course', 1, 2, 5, '{}') RETURNING id) " +
            "INSERT INTO course_offering (id, course_id, semester_id, initiating_faculty_id, delivery_period_id) " +
            "SELECT $2, c.id, $4, $5, $6 FROM c",
            Guid.CreateVersion7(), Guid.CreateVersion7(), sc.Program1, sc.OpenSemester, sc.F1, period);

    // The spare period loses week 14.
    private static Task<int> ShrinkAsync(Session session, Guid period) =>
        session.ExecAsync("UPDATE delivery_period SET week_mask = $2, last_week = 13 WHERE id = $1", period, WeeksEightToThirteen);

    // True once the backend waits for a lock; pg_locks lists the ungranted request whatever the roles involved.
    private static async Task WaitUntilBlockedAsync(TestDatabase database, int pid)
    {
        await using var observer = await database.OpenAsync(DatabaseRoles.Migrator);
        for (var attempt = 0; attempt < 200; attempt++)
        {
            await using var command = new NpgsqlCommand("SELECT EXISTS (SELECT 1 FROM pg_locks WHERE pid = $1 AND NOT granted)", observer);
            command.Parameters.Add(new NpgsqlParameter { Value = pid });
            if (await command.ExecuteScalarAsync(Ct) is true)
            {
                return;
            }

            await Task.Delay(25, Ct);
        }

        throw new TimeoutException($"backend {pid} never waited for a lock");
    }

    [Fact]
    public async Task The_triggers_are_security_invoker_with_a_fixed_search_path()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(The_triggers_are_security_invoker_with_a_fixed_search_path));
        await using var s = await Session.BeginAsync(clone.Database, DatabaseRoles.Migrator);

        (await s.ScalarAsync<long>(
            "SELECT count(*) FROM pg_proc p WHERE p.pronamespace = 'genesis'::regnamespace " +
            "AND p.proname IN ('tg_course_offering_period_share', 'tg_delivery_period_shrink_guard') " +
            "AND NOT p.prosecdef AND p.proconfig @> ARRAY['search_path=genesis, pg_temp']")).Should().Be(2);
        (await s.ScalarAsync<long>(
            "SELECT count(*) FROM pg_trigger WHERE NOT tgisinternal AND tgname IN ('course_offering_period_share', 'delivery_period_shrink_guard')")).Should().Be(2);
    }

    [Fact]
    public async Task A_used_period_cannot_lose_weeks_but_may_gain_them_and_an_unused_one_may_shrink()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(A_used_period_cannot_lose_weeks_but_may_gain_them_and_an_unused_one_may_shrink));
        var sc = clone.Data;
        var spare = await AddSparePeriodAsync(clone);

        await using var api = await Session.BeginAsync(clone.Database, DatabaseRoles.Api);
        await api.ExpectErrorAsync("23514", "delivery_period_in_use", "UPDATE delivery_period SET week_mask = 63, last_week = 6 WHERE id = $1", sc.DeliveryM1);
        (await api.ExecAsync("UPDATE delivery_period SET week_mask = 255, last_week = 8 WHERE id = $1", sc.DeliveryM1)).Should().Be(1);
        (await api.ExecAsync("UPDATE delivery_period SET label = 'Renamed' WHERE id = $1", sc.DeliveryM1)).Should().Be(1);
        (await ShrinkAsync(api, spare)).Should().Be(1);
        await api.CommitAsync();
    }

    [Fact]
    public async Task An_uncommitted_offering_blocks_a_shrink_of_its_period_which_is_then_refused()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(An_uncommitted_offering_blocks_a_shrink_of_its_period_which_is_then_refused));
        var sc = clone.Data;
        var spare = await AddSparePeriodAsync(clone);

        await using var writer = await Session.BeginAsync(clone.Database, DatabaseRoles.Api);
        await writer.SetContextAsync(sc.User1, [sc.F1], FacultySecretariat);
        await InsertOfferingAsync(writer, sc, spare);

        await using var calendar = await Session.BeginAsync(clone.Database, DatabaseRoles.Api);
        // The calendar API's read-only check runs first and cannot see the uncommitted offering: this was the race.
        (await calendar.ScalarAsync<bool>("SELECT genesis.delivery_period_in_use($1)", spare)).Should().BeFalse();
        var pid = await calendar.ScalarAsync<int>("SELECT pg_backend_pid()");
        var shrink = ShrinkAsync(calendar, spare);

        await WaitUntilBlockedAsync(clone.Database, pid);
        shrink.IsCompleted.Should().BeFalse("the shrink waits for the offering writer's lock on the period row");
        await writer.CommitAsync();

        var refused = await SqlHelpers.ExpectSqlStateAsync(() => shrink, "23514", "delivery_period_in_use");
        refused.MessageText.Should().Contain("cannot lose weeks");
    }

    [Fact]
    public async Task A_shrink_in_progress_blocks_a_new_offering_on_the_period_until_it_commits()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(A_shrink_in_progress_blocks_a_new_offering_on_the_period_until_it_commits));
        var sc = clone.Data;
        var spare = await AddSparePeriodAsync(clone);

        await using var calendar = await Session.BeginAsync(clone.Database, DatabaseRoles.Api);
        (await ShrinkAsync(calendar, spare)).Should().Be(1);

        await using var writer = await Session.BeginAsync(clone.Database, DatabaseRoles.Api);
        await writer.SetContextAsync(sc.User1, [sc.F1], FacultySecretariat);
        var pid = await writer.ScalarAsync<int>("SELECT pg_backend_pid()");
        var insert = InsertOfferingAsync(writer, sc, spare);

        await WaitUntilBlockedAsync(clone.Database, pid);
        insert.IsCompleted.Should().BeFalse("the offering writer waits for the week-mask change on its period");
        await calendar.CommitAsync();

        (await insert).Should().Be(1, "the offering is created against the period as it now stands");
        await writer.CommitAsync();

        await using var check = await Session.BeginAsync(clone.Database, DatabaseRoles.Migrator);
        (await check.ScalarAsync<long>("SELECT week_mask FROM delivery_period WHERE id = $1", spare)).Should().Be(WeeksEightToThirteen);
        (await check.ScalarAsync<long>("SELECT count(*) FROM course_offering WHERE delivery_period_id = $1", spare)).Should().Be(1);
    }

    [Fact]
    public async Task Pointing_an_existing_offering_at_another_period_also_serialises_with_a_shrink()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(Pointing_an_existing_offering_at_another_period_also_serialises_with_a_shrink));
        var sc = clone.Data;
        var spare = await AddSparePeriodAsync(clone);

        await using var writer = await Session.BeginAsync(clone.Database, DatabaseRoles.Api);
        await writer.SetContextAsync(sc.User1, [sc.F1], FacultySecretariat);
        (await writer.ExecAsync("UPDATE course_offering SET delivery_period_id = $2 WHERE id = $1", sc.Offering, spare)).Should().Be(1);

        await using var calendar = await Session.BeginAsync(clone.Database, DatabaseRoles.Api);
        var pid = await calendar.ScalarAsync<int>("SELECT pg_backend_pid()");
        var shrink = ShrinkAsync(calendar, spare);

        await WaitUntilBlockedAsync(clone.Database, pid);
        await writer.CommitAsync();

        await SqlHelpers.ExpectSqlStateAsync(() => shrink, "23514", "delivery_period_in_use");
    }
}
