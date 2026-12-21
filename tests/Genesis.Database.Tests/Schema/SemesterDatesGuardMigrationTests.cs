using Genesis.Database.Tests.Infrastructure;
using Npgsql;

namespace Genesis.Database.Tests.Schema;

/// <summary>
/// The SemesterDatesGuard migration (SRS-CAL-02): two semesters of the same academic year cannot share a day
/// (<c>semester_no_overlap</c>), and a semester lies inside its academic year, checked from the semester and from the
/// year (<c>semester_within_year</c>). The scenario's open semester is semester 2 of 2026-2027, 2027-03-01 to 2027-07-15,
/// in the year 2026-10-01 to 2027-09-30.
/// </summary>
public sealed class SemesterDatesGuardMigrationTests(PostgresFixture fixture)
{
    private const string InsertSemester =
        "INSERT INTO semester (id, academic_year_id, number, start_date, end_date) " +
        "SELECT $1, academic_year_id, 1, $2::date, $3::date FROM semester WHERE id = $4";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<Guid> YearOfAsync(Session s, Guid semester) =>
        await s.ScalarAsync<Guid>("SELECT academic_year_id FROM semester WHERE id = $1", semester);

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
    public async Task The_constraint_and_the_triggers_exist_and_the_functions_are_security_invoker()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(The_constraint_and_the_triggers_exist_and_the_functions_are_security_invoker));
        await using var s = await Session.BeginAsync(clone.Database, DatabaseRoles.Migrator);

        (await s.ScalarAsync<string>(
            "SELECT contype::text FROM pg_constraint WHERE conrelid = 'genesis.semester'::regclass AND conname = 'semester_no_overlap'")).Should().Be("x");
        (await s.ScalarAsync<long>(
            "SELECT count(*) FROM pg_proc p WHERE p.pronamespace = 'genesis'::regnamespace " +
            "AND p.proname IN ('tg_semester_within_year', 'tg_academic_year_semesters_within') " +
            "AND NOT p.prosecdef AND p.proconfig @> ARRAY['search_path=genesis, pg_temp']")).Should().Be(2);
        (await s.ScalarAsync<long>(
            "SELECT count(*) FROM pg_trigger WHERE NOT tgisinternal AND tgname IN ('semester_within_year', 'academic_year_semesters_within')")).Should().Be(2);
    }

    [Theory]
    [InlineData("2026-10-01", "2027-03-01")] // ends on the first day of semester 2
    [InlineData("2027-07-15", "2027-09-30")] // starts on its last day
    [InlineData("2027-04-01", "2027-05-01")] // inside it
    [InlineData("2026-10-01", "2027-09-30")] // around it
    public async Task SRS_CAL_02_a_semester_sharing_a_day_with_another_of_the_year_is_refused(string start, string end)
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(SRS_CAL_02_a_semester_sharing_a_day_with_another_of_the_year_is_refused) + start);
        await using var api = await Session.BeginAsync(clone.Database, DatabaseRoles.Api);

        await api.ExpectErrorAsync("23P01", "semester_no_overlap", InsertSemester, Guid.CreateVersion7(), start, end, clone.Data.OpenSemester);
    }

    [Fact]
    public async Task SRS_CAL_02_adjacent_semesters_and_semesters_of_other_years_are_accepted()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(SRS_CAL_02_adjacent_semesters_and_semesters_of_other_years_are_accepted));
        var sc = clone.Data;
        await using var api = await Session.BeginAsync(clone.Database, DatabaseRoles.Api);

        (await api.ExecAsync(InsertSemester, Guid.CreateVersion7(), "2026-10-01", "2027-02-28", sc.OpenSemester)).Should().Be(1, "it ends the day before semester 2 starts");

        // The archived semester of 2025-2026 runs 2026-03-01 to 2026-07-15; a semester of another year may share its days.
        var otherYear = Guid.CreateVersion7();
        await api.ExecAsync("INSERT INTO academic_year (id, label, start_date, end_date) VALUES ($1, '2040-2041', '2026-01-01', '2026-12-31')", otherYear);
        (await api.ExecAsync(
            "INSERT INTO semester (id, academic_year_id, number, start_date, end_date) VALUES ($1, $2, 1, '2026-03-01', '2026-07-15')",
            Guid.CreateVersion7(), otherYear)).Should().Be(1);
        await api.CommitAsync();
    }

    [Fact]
    public async Task SRS_CAL_02_moving_a_semester_onto_another_of_its_year_is_refused()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(SRS_CAL_02_moving_a_semester_onto_another_of_its_year_is_refused));
        var sc = clone.Data;
        var first = Guid.CreateVersion7();
        await using var api = await Session.BeginAsync(clone.Database, DatabaseRoles.Api);
        await api.ExecAsync(InsertSemester, first, "2026-10-01", "2027-02-15", sc.OpenSemester);

        await api.ExpectErrorAsync("23P01", "semester_no_overlap", "UPDATE semester SET end_date = '2027-03-01' WHERE id = $1", first);
        (await api.ExecAsync("UPDATE semester SET end_date = '2027-02-28' WHERE id = $1", first)).Should().Be(1);
    }

    [Theory]
    [InlineData("2026-09-30", "2027-02-15")] // starts the day before the year
    [InlineData("2027-08-01", "2027-10-01")] // ends the day after it
    public async Task SRS_CAL_02_a_semester_outside_its_academic_year_is_refused(string start, string end)
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(SRS_CAL_02_a_semester_outside_its_academic_year_is_refused) + start);
        var sc = clone.Data;
        await using var api = await Session.BeginAsync(clone.Database, DatabaseRoles.Api);

        await api.ExpectErrorAsync("23514", "semester_within_year", InsertSemester, Guid.CreateVersion7(), start, end, sc.OpenSemester);
        await api.ExpectErrorAsync("23514", "semester_within_year", "UPDATE semester SET end_date = '2027-10-01' WHERE id = $1", sc.OpenSemester);
        (await api.ExecAsync(InsertSemester, Guid.CreateVersion7(), "2026-10-01", "2027-02-15", sc.OpenSemester)).Should().Be(1, "both its first and last day may be the year's");
    }

    [Fact]
    public async Task SRS_CAL_02_a_year_cannot_shrink_past_its_semesters_but_may_grow_or_shrink_around_them()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(SRS_CAL_02_a_year_cannot_shrink_past_its_semesters_but_may_grow_or_shrink_around_them));
        await using var api = await Session.BeginAsync(clone.Database, DatabaseRoles.Api);
        var year = await YearOfAsync(api, clone.Data.OpenSemester);

        await api.ExpectErrorAsync("23514", "semester_within_year", "UPDATE academic_year SET end_date = '2027-07-14' WHERE id = $1", year);
        await api.ExpectErrorAsync("23514", "semester_within_year", "UPDATE academic_year SET start_date = '2027-03-02' WHERE id = $1", year);
        (await api.ExecAsync("UPDATE academic_year SET end_date = '2027-07-15' WHERE id = $1", year)).Should().Be(1);
        (await api.ExecAsync("UPDATE academic_year SET start_date = '2026-09-01', end_date = '2027-09-30' WHERE id = $1", year)).Should().Be(1);
        await api.CommitAsync();
    }

    [Fact]
    public async Task SRS_CAL_02_a_year_shrinking_concurrently_with_a_new_semester_is_refused_after_the_semester_commits()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(SRS_CAL_02_a_year_shrinking_concurrently_with_a_new_semester_is_refused_after_the_semester_commits));
        var sc = clone.Data;

        await using var writer = await Session.BeginAsync(clone.Database, DatabaseRoles.Api);
        (await writer.ExecAsync(InsertSemester, Guid.CreateVersion7(), "2026-10-01", "2027-02-15", sc.OpenSemester)).Should().Be(1);

        await using var calendar = await Session.BeginAsync(clone.Database, DatabaseRoles.Api);
        var year = await YearOfAsync(calendar, sc.OpenSemester);
        var pid = await calendar.ScalarAsync<int>("SELECT pg_backend_pid()");
        // Does not reach the uncommitted semester 1 by snapshot; it must wait for the writer's lock on the year row.
        var shrink = calendar.ExecAsync("UPDATE academic_year SET start_date = '2027-01-01' WHERE id = $1", year);

        await WaitUntilBlockedAsync(clone.Database, pid);
        shrink.IsCompleted.Should().BeFalse("the change of the year's dates waits for the semester writer's lock on the year row");
        await writer.CommitAsync();

        await SqlHelpers.ExpectSqlStateAsync(() => shrink, "23514", "semester_within_year");
    }

    [Fact]
    public async Task SRS_CAL_02_a_semester_inserted_while_its_year_shrinks_is_checked_against_the_new_dates()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(SRS_CAL_02_a_semester_inserted_while_its_year_shrinks_is_checked_against_the_new_dates));
        var sc = clone.Data;

        await using var calendar = await Session.BeginAsync(clone.Database, DatabaseRoles.Api);
        var year = await YearOfAsync(calendar, sc.OpenSemester);
        (await calendar.ExecAsync("UPDATE academic_year SET start_date = '2027-01-01' WHERE id = $1", year)).Should().Be(1);

        await using var writer = await Session.BeginAsync(clone.Database, DatabaseRoles.Api);
        var pid = await writer.ScalarAsync<int>("SELECT pg_backend_pid()");
        var insert = writer.ExecAsync(InsertSemester, Guid.CreateVersion7(), "2026-10-01", "2027-02-15", sc.OpenSemester);

        await WaitUntilBlockedAsync(clone.Database, pid);
        insert.IsCompleted.Should().BeFalse("the semester writer waits for the change of its year's dates");
        await calendar.CommitAsync();

        await SqlHelpers.ExpectSqlStateAsync(() => insert, "23514", "semester_within_year");
    }
}
