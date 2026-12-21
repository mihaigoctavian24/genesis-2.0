using System.Net;
using Genesis.Contracts.Calendar;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Calendar;

/// <summary>
/// SRS-CAL-02 over HTTP: two semesters of the same academic year cannot share a day. Creating a year with overlapping
/// semesters, creating a semester over another one and moving a semester's dates onto another one are refused with
/// 409 <c>calendar.semester.overlaps</c>, and nothing is written. The database's exclusion constraint holds the same rule
/// against concurrent writers (<c>SemesterDatesGuardMigrationTests</c>).
/// </summary>
public sealed class SRS_CAL_02_SemesterOverlapApiTests(PostgresFixture fixture) : IAsyncLifetime
{
    private CalendarTestData _data = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _data = await CalendarTestData.CreateAsync(fixture, nameof(SRS_CAL_02_SemesterOverlapApiTests));

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    private async Task<SemesterDto[]> CreateYearWithBothSemestersAsync(string label)
    {
        var year = SRS_CAL_02_SemesterCreationTests.Year202627();
        var created = await CalendarApiCalls.CreateYearAsync(_data.AsSg(), label, year.StartDate, year.EndDate, year.Semesters, Ct);
        return (await _data.AsSg().GetFromJsonAsync<SemesterDto[]>($"/api/v1/semesters?academicYear={created.Id}", Ct))!;
    }

    private async Task<long> CountAsync(string sql, params object?[] args)
    {
        await using var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
        return await s.ScalarAsync<long>(sql, args);
    }

    private async Task<HttpResponseMessage> PatchAsync(Guid semester, object body)
    {
        var client = _data.AsSg();
        var etag = await CalendarApiCalls.SemesterETagAsync(client, semester, Ct);
        return await CalendarApiCalls.PatchSemesterAsync(client, semester, body, etag, Ct);
    }

    [Fact]
    public async Task SRS_CAL_02_a_year_whose_two_semesters_share_a_day_is_409_overlaps_and_writes_nothing()
    {
        var request = SRS_CAL_02_SemesterCreationTests.Year202627("2041-2042");
        request = request with { Semesters = [request.Semesters![0], request.Semesters[1] with { StartDate = new DateOnly(2027, 1, 23), Vacations = [] }] };

        var response = await _data.AsSg().PostAsJsonAsync("/api/v1/academic-years", request, Ct);

        var problem = await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.Conflict, "calendar.semester.overlaps", Ct);
        problem.Detail.Should().Contain("semester 1");
        (await CountAsync("SELECT count(*) FROM academic_year WHERE label = '2041-2042'")).Should().Be(0);
    }

    [Fact]
    public async Task SRS_CAL_02_a_semester_created_over_another_of_its_year_is_409_overlaps_and_writes_nothing()
    {
        var year = await CalendarApiCalls.CreateYearAsync(_data.AsSg(), "2042-2043", new DateOnly(2026, 9, 28), new DateOnly(2027, 9, 30), ct: Ct);
        await CalendarApiCalls.CreateSemesterAsync(_data.AsSg(), new SemesterCreate(year.Id, 1, new DateOnly(2026, 9, 28), new DateOnly(2027, 1, 23), []), Ct);

        var response = await _data.AsSg().PostAsJsonAsync(
            "/api/v1/semesters", new SemesterCreate(year.Id, 2, new DateOnly(2027, 1, 18), new DateOnly(2027, 6, 6), []), Ct);

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.Conflict, "calendar.semester.overlaps", Ct);
        (await CountAsync("SELECT count(*) FROM semester WHERE academic_year_id = $1", year.Id)).Should().Be(1);
    }

    [Fact]
    public async Task SRS_CAL_02_a_semester_starting_the_day_after_the_other_ends_is_accepted()
    {
        var year = await CalendarApiCalls.CreateYearAsync(_data.AsSg(), "2043-2044", new DateOnly(2026, 9, 28), new DateOnly(2027, 9, 30), ct: Ct);
        await CalendarApiCalls.CreateSemesterAsync(_data.AsSg(), new SemesterCreate(year.Id, 1, new DateOnly(2026, 9, 28), new DateOnly(2027, 1, 24), []), Ct);

        var second = await CalendarApiCalls.CreateSemesterAsync(
            _data.AsSg(), new SemesterCreate(year.Id, 2, new DateOnly(2027, 1, 25), new DateOnly(2027, 6, 6), []), Ct);

        second.Number.Should().Be(2);
    }

    [Fact]
    public async Task SRS_CAL_02_the_same_number_twice_stays_409_already_exists_even_when_the_dates_overlap()
    {
        var year = await CalendarApiCalls.CreateYearAsync(_data.AsSg(), "2044-2045", new DateOnly(2026, 9, 28), new DateOnly(2027, 9, 30), ct: Ct);
        var request = new SemesterCreate(year.Id, 1, new DateOnly(2026, 9, 28), new DateOnly(2027, 1, 23), []);
        await CalendarApiCalls.CreateSemesterAsync(_data.AsSg(), request, Ct);

        var response = await _data.AsSg().PostAsJsonAsync("/api/v1/semesters", request, Ct);

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.Conflict, "calendar.semester.already_exists", Ct);
    }

    [Fact]
    public async Task SRS_CAL_02_moving_the_end_of_semester_1_onto_semester_2_is_409_overlaps_and_changes_nothing()
    {
        var semesters = await CreateYearWithBothSemestersAsync("2045-2046");

        var response = await PatchAsync(semesters[0].Id, new { endDate = "2027-02-22" });

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.Conflict, "calendar.semester.overlaps", Ct);
        (await CountAsync("SELECT count(*) FROM semester WHERE id = $1 AND end_date = '2027-01-23'", semesters[0].Id)).Should().Be(1);
    }

    [Fact]
    public async Task SRS_CAL_02_moving_the_start_of_semester_2_onto_semester_1_is_409_but_up_to_the_next_day_is_accepted()
    {
        var semesters = await CreateYearWithBothSemestersAsync("2046-2047");

        var refused = await PatchAsync(semesters[1].Id, new { startDate = "2027-01-23" });
        await CalendarApiCalls.ExpectProblemAsync(refused, HttpStatusCode.Conflict, "calendar.semester.overlaps", Ct);

        var accepted = await PatchAsync(semesters[1].Id, new { startDate = "2027-01-24" });
        accepted.StatusCode.Should().Be(HttpStatusCode.OK, because: await accepted.Content.ReadAsStringAsync(Ct));
    }
}
