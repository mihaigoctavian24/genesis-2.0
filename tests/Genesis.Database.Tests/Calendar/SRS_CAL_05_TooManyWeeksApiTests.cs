using System.Diagnostics;
using System.Net;
using Genesis.Contracts.Calendar;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Calendar;

/// <summary>SRS-CAL-05 over HTTP (D-19): a semester of more than 63 teaching weeks is refused and nothing is written; 63 weeks is accepted.</summary>
public sealed class SRS_CAL_05_TooManyWeeksApiTests(PostgresFixture fixture) : IAsyncLifetime
{
    private CalendarTestData _data = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _data = await CalendarTestData.CreateAsync(fixture, nameof(SRS_CAL_05_TooManyWeeksApiTests));

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    [Fact]
    public async Task SRS_CAL_05_a_semester_of_64_teaching_weeks_is_422_too_many_weeks_and_writes_nothing()
    {
        var year = await CalendarApiCalls.CreateYearAsync(_data.AsSg(), "2026-2027", new DateOnly(2026, 9, 28), new DateOnly(2029, 9, 30), ct: Ct);
        var start = new DateOnly(2026, 9, 28);
        var before = await CountsAsync();

        var response = await _data.AsSg().PostAsJsonAsync(
            "/api/v1/semesters", new SemesterCreate(year.Id, 1, start, start.AddDays((64 * 7) - 1), []), Ct);

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.UnprocessableEntity, "calendar.semester.too_many_weeks", Ct);
        (await CountsAsync()).Should().Be(before);
    }

    [Fact]
    public async Task SRS_CAL_05_a_semester_of_exactly_63_teaching_weeks_is_created_with_all_63_bits_in_the_full_period()
    {
        var year = await CalendarApiCalls.CreateYearAsync(_data.AsSg(), "2027-2028", new DateOnly(2027, 9, 27), new DateOnly(2029, 9, 30), ct: Ct);
        var start = new DateOnly(2027, 9, 27);

        var semester = await CalendarApiCalls.CreateSemesterAsync(
            _data.AsSg(), new SemesterCreate(year.Id, 1, start, start.AddDays((63 * 7) - 1), []), Ct);

        semester.WeekCount.Should().Be(63);
        await using var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
        (await s.ScalarAsync<long>("SELECT week_mask FROM delivery_period WHERE semester_id = $1 AND code = 'FULL'", semester.Id)).Should().Be(long.MaxValue);
    }

    [Fact]
    public async Task SRS_CAL_05_a_span_of_the_whole_calendar_is_refused_as_too_many_weeks_within_two_seconds()
    {
        var year = await CalendarApiCalls.CreateYearAsync(_data.AsSg(), "2028-2029", new DateOnly(2028, 9, 25), new DateOnly(2029, 9, 30), ct: Ct);
        var clock = Stopwatch.StartNew();

        var response = await _data.AsSg().PostAsJsonAsync(
            "/api/v1/semesters", new SemesterCreate(year.Id, 1, DateOnly.MinValue, DateOnly.MaxValue, [new DateRangeDto(DateOnly.MinValue, DateOnly.MaxValue)]), Ct);

        clock.Stop();
        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.UnprocessableEntity, "calendar.semester.too_many_weeks", Ct);
        clock.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task SRS_CAL_05_more_than_64_vacation_ranges_are_422_validation_failed()
    {
        var year = await CalendarApiCalls.CreateYearAsync(_data.AsSg(), "2029-2030", new DateOnly(2029, 9, 24), new DateOnly(2030, 9, 30), ct: Ct);
        var vacations = Enumerable.Range(0, 65).Select(i => new DateRangeDto(new DateOnly(2029, 10, 1).AddDays(i * 2), new DateOnly(2029, 10, 1).AddDays(i * 2))).ToList();

        var response = await _data.AsSg().PostAsJsonAsync(
            "/api/v1/semesters", new SemesterCreate(year.Id, 1, new DateOnly(2029, 9, 24), new DateOnly(2030, 2, 3), vacations), Ct);

        var problem = await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);
        problem.Errors.Should().ContainKey("vacations");
    }

    [Fact]
    public async Task SRS_CAL_05_a_semester_with_dates_around_the_calendar_minimum_is_refused_not_a_server_error()
    {
        var year = await CalendarApiCalls.CreateYearAsync(_data.AsSg(), "2030-2031", new DateOnly(2030, 9, 30), new DateOnly(2031, 9, 30), ct: Ct);

        var response = await _data.AsSg().PostAsJsonAsync(
            "/api/v1/semesters", new SemesterCreate(year.Id, 1, new DateOnly(1, 1, 3), new DateOnly(1, 6, 1), []), Ct);

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);
    }

    private async Task<(long Semesters, long Weeks, long Periods, long Exceptions)> CountsAsync()
    {
        await using var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
        return (
            await s.ScalarAsync<long>("SELECT count(*) FROM semester"),
            await s.ScalarAsync<long>("SELECT count(*) FROM teaching_week"),
            await s.ScalarAsync<long>("SELECT count(*) FROM delivery_period"),
            await s.ScalarAsync<long>("SELECT count(*) FROM calendar_exception"));
    }
}
