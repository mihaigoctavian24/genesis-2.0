using System.Net;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Calendar.Application;
using Genesis.Contracts.Calendar;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;
using Genesis.Scheduling.Model;
using Microsoft.Extensions.DependencyInjection;

namespace Genesis.Database.Tests.Calendar;

/// <summary>
/// SRS-CAL-06: holidays, no-teaching days and make-up days for the university or one faculty; the day must fall in a teaching
/// week, duplicates are refused, the days stay editable after publication, and the holiday mask follows the faculty (D-23).
/// </summary>
public sealed class SRS_CAL_06_CalendarExceptionTests(PostgresFixture fixture) : IAsyncLifetime
{
    // Week 3 starts on 2026-10-12 and week 10 on 2026-11-30.
    private static readonly DateOnly TuesdayOfWeek10 = new(2026, 12, 1);
    private static readonly DateOnly WednesdayOfWeek3 = new(2026, 10, 14);

    private CalendarTestData _data = null!;
    private SemesterDto _semester = null!;
    private Guid _facultyA;
    private Guid _facultyB;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _data = await CalendarTestData.CreateAsync(fixture, nameof(SRS_CAL_06_CalendarExceptionTests));
        var year = SRS_CAL_02_SemesterCreationTests.Year202627();
        var created = await CalendarApiCalls.CreateYearAsync(_data.AsSg(), "2026-2027", year.StartDate, year.EndDate, year.Semesters, Ct);
        _semester = (await _data.AsSg().GetFromJsonAsync<SemesterDto[]>($"/api/v1/semesters?academicYear={created.Id}", Ct))![0];
        _facultyA = await _data.SeedFacultyAsync();
        _facultyB = await _data.SeedFacultyAsync();
    }

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    [Fact]
    public async Task SRS_CAL_06_a_university_day_and_a_faculty_day_shape_the_holiday_mask_per_faculty()
    {
        (await PostAsync(new(TuesdayOfWeek10, "no_teaching", null, "Ziua Națională"))).StatusCode.Should().Be(HttpStatusCode.Created);
        (await PostAsync(new(WednesdayOfWeek3, "holiday", _facultyA, null))).StatusCode.Should().Be(HttpStatusCode.Created);

        var view = (await CalendarAsync())!;

        view.HolidayMask(2, _facultyB).Should().Be(WeekMask.FromWeek(10));
        view.HolidayMask(2, _facultyA).Should().Be(WeekMask.FromWeek(10));
        view.HolidayMask(3, _facultyA).Should().Be(WeekMask.FromWeek(3));
        view.HolidayMask(3, _facultyB).Should().Be(WeekMask.Empty, because: "a faculty A holiday does not close faculty B");
        view.HolidayMask(3, null).Should().Be(WeekMask.Empty);
    }

    [Fact]
    public async Task A_makeup_day_does_not_close_the_weekday()
    {
        (await PostAsync(new(WednesdayOfWeek3, "makeup_day", null, "Recuperare"))).StatusCode.Should().Be(HttpStatusCode.Created);

        (await CalendarAsync())!.HolidayMask(3, null).Should().Be(WeekMask.Empty);
    }

    [Fact]
    public async Task The_created_exception_is_returned_with_its_location_and_a_trimmed_note()
    {
        var response = await PostAsync(new(TuesdayOfWeek10, "holiday", _facultyA, "  Sărbătoare  "));

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = (await response.Content.ReadFromJsonAsync<CalendarExceptionDto>(Ct))!;
        (created.Day, created.Kind, created.FacultyId, created.Note).Should().Be((TuesdayOfWeek10, "holiday", _facultyA, "Sărbătoare"));
        response.Headers.Location!.ToString().Should().EndWith($"/api/v1/semesters/{_semester.Id}/exceptions/{created.Id}");
    }

    [Fact]
    public async Task The_same_global_day_twice_is_409_but_the_same_day_for_a_faculty_is_allowed()
    {
        (await PostAsync(new(TuesdayOfWeek10, "holiday", null, null))).StatusCode.Should().Be(HttpStatusCode.Created);

        var again = await PostAsync(new(TuesdayOfWeek10, "no_teaching", null, null));
        await CalendarApiCalls.ExpectProblemAsync(again, HttpStatusCode.Conflict, "calendar.exception.already_exists", Ct);

        (await PostAsync(new(TuesdayOfWeek10, "holiday", _facultyA, null))).StatusCode.Should().Be(HttpStatusCode.Created);
        var facultyTwice = await PostAsync(new(TuesdayOfWeek10, "holiday", _facultyA, null));
        await CalendarApiCalls.ExpectProblemAsync(facultyTwice, HttpStatusCode.Conflict, "calendar.exception.already_exists", Ct);
    }

    [Theory]
    [InlineData("2026-12-23", "a day inside the skipped vacation weeks")]
    [InlineData("2027-02-01", "a day after the last teaching week")]
    [InlineData("2026-09-01", "a day before the semester")]
    public async Task A_day_outside_the_teaching_weeks_is_422_week_outside_semester(string day, string why)
    {
        var response = await PostAsync(new(DateOnly.Parse(day, System.Globalization.CultureInfo.InvariantCulture), "holiday", null, null));

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.UnprocessableEntity, "calendar.week_outside_semester", Ct);
        why.Should().NotBeEmpty();
    }

    [Theory]
    [InlineData("""{"kind":"holiday"}""")]
    [InlineData("""{"day":"2026-12-01"}""")]
    [InlineData("""{"day":"2026-12-01","kind":null}""")]
    public async Task A_missing_or_null_required_member_is_400_request_malformed(string json)
    {
        using var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");

        using var response = await _data.AsSg().PostAsync($"/api/v1/semesters/{_semester.Id}/exceptions", content, Ct);

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.BadRequest, "request.malformed", Ct);
    }

    [Fact]
    public async Task The_optional_members_may_be_omitted()
    {
        using var content = new StringContent("""{"day":"2026-12-01","kind":"holiday"}""", System.Text.Encoding.UTF8, "application/json");

        using var response = await _data.AsSg().PostAsync($"/api/v1/semesters/{_semester.Id}/exceptions", content, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.Created, because: await response.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task An_unknown_faculty_is_422_validation_failed()
    {
        var response = await PostAsync(new(TuesdayOfWeek10, "holiday", Guid.NewGuid(), null));

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);
    }

    [Fact]
    public async Task An_unknown_kind_and_a_long_note_are_422()
    {
        var kind = await PostAsync(new(TuesdayOfWeek10, "vacation", null, null));
        var problem = await CalendarApiCalls.ExpectProblemAsync(kind, HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);
        problem.Errors!.Keys.Should().Contain("kind");

        var note = await PostAsync(new(TuesdayOfWeek10, "holiday", null, new string('x', 501)));
        var noteProblem = await CalendarApiCalls.ExpectProblemAsync(note, HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);
        noteProblem.Errors!.Keys.Should().Contain("note");

        (await PostAsync(new(TuesdayOfWeek10, "holiday", null, new string('x', 500)))).StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task After_a_timetable_is_published_exceptions_can_still_be_added_and_removed()
    {
        await _data.PublishTimetableVersionAsync(_semester.Id);

        var created = await PostAsync(new(TuesdayOfWeek10, "holiday", null, null));
        created.StatusCode.Should().Be(HttpStatusCode.Created, because: await created.Content.ReadAsStringAsync(Ct));
        var id = (await created.Content.ReadFromJsonAsync<CalendarExceptionDto>(Ct))!.Id;

        using var deleted = await _data.AsSg().DeleteAsync($"/api/v1/semesters/{_semester.Id}/exceptions/{id}", Ct);

        deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task The_list_with_a_faculty_filter_has_the_global_days_and_that_faculty_only()
    {
        var seeded = await SeededExceptionCountAsync();
        await PostAsync(new(TuesdayOfWeek10, "no_teaching", null, null));
        await PostAsync(new(WednesdayOfWeek3, "holiday", _facultyA, null));
        await PostAsync(new(new DateOnly(2026, 10, 15), "holiday", _facultyB, null));

        var forA = await ListAsync($"?faculty={_facultyA}");
        var all = await ListAsync(string.Empty);

        forA.Select(e => e.Day).Should().Equal(WednesdayOfWeek3, TuesdayOfWeek10);
        all.Should().HaveCount(3 + seeded);
        all.Select(e => e.Day).Should().BeInAscendingOrder();
    }

    [Fact]
    public async Task Delete_removes_the_day_and_an_unknown_id_is_404()
    {
        var created = await PostAsync(new(TuesdayOfWeek10, "holiday", null, null));
        var id = (await created.Content.ReadFromJsonAsync<CalendarExceptionDto>(Ct))!.Id;

        using var deleted = await _data.AsSg().DeleteAsync($"/api/v1/semesters/{_semester.Id}/exceptions/{id}", Ct);
        using var again = await _data.AsSg().DeleteAsync($"/api/v1/semesters/{_semester.Id}/exceptions/{id}", Ct);
        using var unknown = await _data.AsSg().DeleteAsync($"/api/v1/semesters/{_semester.Id}/exceptions/{Guid.NewGuid()}", Ct);

        deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
        again.StatusCode.Should().Be(HttpStatusCode.NotFound);
        unknown.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await CalendarAsync())!.HolidayMask(2, null).Should().Be(WeekMask.Empty);
    }

    [Fact]
    public async Task A_user_without_roles_is_403_on_post_and_delete_and_404_on_a_setup_semester_read()
    {
        var plain = _data.AsUserWithoutRoles();
        using var post = await plain.PostAsJsonAsync($"/api/v1/semesters/{_semester.Id}/exceptions", new CalendarExceptionCreate(TuesdayOfWeek10, "holiday", null, null), Ct);
        using var delete = await plain.DeleteAsync($"/api/v1/semesters/{_semester.Id}/exceptions/{Guid.NewGuid()}", Ct);
        using var read = await plain.GetAsync($"/api/v1/semesters/{_semester.Id}/exceptions", Ct);

        post.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        delete.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        read.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task An_exception_of_an_unknown_semester_is_404()
    {
        using var post = await _data.AsSg().PostAsJsonAsync($"/api/v1/semesters/{Guid.NewGuid()}/exceptions", new CalendarExceptionCreate(TuesdayOfWeek10, "holiday", null, null), Ct);

        post.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private Task<HttpResponseMessage> PostAsync(CalendarExceptionCreate body) =>
        _data.AsSg().PostAsJsonAsync($"/api/v1/semesters/{_semester.Id}/exceptions", body, Ct);

    private async Task<CalendarExceptionDto[]> ListAsync(string query) =>
        (await _data.AsSg().GetFromJsonAsync<CalendarExceptionDto[]>($"/api/v1/semesters/{_semester.Id}/exceptions{query}", Ct))!;

    private async Task<int> SeededExceptionCountAsync()
    {
        await using var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
        return (int)await s.ScalarAsync<long>("SELECT count(*) FROM calendar_exception WHERE semester_id = $1", _semester.Id);
    }

    private async Task<Genesis.Api.Modules.Calendar.Public.SemesterCalendarView?> CalendarAsync()
    {
        var unitOfWork = _data.Factory.Services.GetRequiredService<IUnitOfWork>();
        var caller = new FixedCaller(_data.Actor, "general_secretariat");
        return await new SemesterCalendar(new CalendarReadScope(unitOfWork, caller), new SemesterCalendarReader(new CalendarAccess(caller))).GetAsync(_semester.Id, Ct);
    }
}
