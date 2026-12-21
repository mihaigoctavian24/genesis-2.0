using System.Net;
using Genesis.Contracts.Calendar;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Calendar;

/// <summary>D-25 and D-30: a semester in setup exists only for SG and admin; reads need authentication, writes the calendar role.</summary>
public sealed class SemesterVisibilityTests(PostgresFixture fixture) : IAsyncLifetime
{
    private CalendarTestData _data = null!;
    private AcademicYearDto _year = null!;
    private SemesterDto _setup = null!;
    private SemesterDto _planning = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _data = await CalendarTestData.CreateAsync(fixture, nameof(SemesterVisibilityTests));
        _year = await CalendarApiCalls.CreateYearAsync(_data.AsSg(), "2026-2027", new DateOnly(2026, 9, 28), new DateOnly(2027, 9, 30), ct: Ct);
        _setup = await CalendarApiCalls.CreateSemesterAsync(
            _data.AsSg(), new SemesterCreate(_year.Id, 1, new DateOnly(2026, 9, 28), new DateOnly(2027, 1, 23), []), Ct);
        _planning = await CalendarApiCalls.CreateSemesterAsync(
            _data.AsSg(), new SemesterCreate(_year.Id, 2, new DateOnly(2027, 2, 22), new DateOnly(2027, 6, 6), []), Ct);

        await using var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
        await s.ExecAsync("UPDATE semester SET status = 'planning' WHERE id = $1", _planning.Id);
        await s.CommitAsync();
    }

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    [Fact]
    public async Task D_25_a_setup_semester_is_omitted_from_the_list_for_a_user_without_roles()
    {
        var list = await _data.AsUserWithoutRoles().GetFromJsonAsync<SemesterDto[]>("/api/v1/semesters", Ct);

        list!.Select(s => s.Id).Should().Equal(_planning.Id);
    }

    [Theory]
    [InlineData("sg")]
    [InlineData("admin")]
    public async Task D_25_sg_and_admin_see_the_setup_semester_in_the_list_and_by_id(string who)
    {
        using var client = who == "sg" ? _data.AsSg() : _data.AsAdmin();

        var list = await client.GetFromJsonAsync<SemesterDto[]>("/api/v1/semesters", Ct);
        var detail = await client.GetAsync($"/api/v1/semesters/{_setup.Id}", Ct);

        list!.Select(s => s.Id).Should().Equal(_setup.Id, _planning.Id);
        detail.StatusCode.Should().Be(HttpStatusCode.OK);
        (await detail.Content.ReadFromJsonAsync<SemesterDto>(Ct))!.Status.Should().Be("setup");
    }

    [Theory]
    [InlineData("/api/v1/semesters/{0}")]
    [InlineData("/api/v1/semesters/{0}/weeks")]
    public async Task D_25_detail_and_weeks_of_a_setup_semester_are_404_for_a_user_without_roles(string route)
    {
        var response = await _data.AsUserWithoutRoles().GetAsync(string.Format(System.Globalization.CultureInfo.InvariantCulture, route, _setup.Id), Ct);

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.NotFound, "resource.not_found", Ct);
    }

    [Fact]
    public async Task D_25_an_unknown_id_answers_exactly_like_an_invisible_one()
    {
        var unknown = await _data.AsSg().GetAsync($"/api/v1/semesters/{Guid.CreateVersion7()}", Ct);
        var invisible = await _data.AsUserWithoutRoles().GetAsync($"/api/v1/semesters/{_setup.Id}", Ct);

        var unknownProblem = await CalendarApiCalls.ExpectProblemAsync(unknown, HttpStatusCode.NotFound, "resource.not_found", Ct);
        var invisibleProblem = await CalendarApiCalls.ExpectProblemAsync(invisible, HttpStatusCode.NotFound, "resource.not_found", Ct);
        invisibleProblem.Detail.Should().Be(unknownProblem.Detail, because: "nothing tells an invisible semester from a missing one");
    }

    [Fact]
    public async Task D_25_a_planning_semester_is_visible_to_a_user_without_roles_with_its_weeks()
    {
        var detail = await _data.AsUserWithoutRoles().GetFromJsonAsync<SemesterDto>($"/api/v1/semesters/{_planning.Id}", Ct);
        var weeks = await _data.AsUserWithoutRoles().GetFromJsonAsync<TeachingWeekDto[]>($"/api/v1/semesters/{_planning.Id}/weeks", Ct);

        detail!.Status.Should().Be("planning");
        weeks.Should().HaveCount(15);
    }

    [Fact]
    public async Task D_25_the_status_and_year_filters_narrow_the_list()
    {
        var planning = await _data.AsSg().GetFromJsonAsync<SemesterDto[]>($"/api/v1/semesters?academicYear={_year.Id}&status=planning", Ct);
        var other = await _data.AsSg().GetFromJsonAsync<SemesterDto[]>($"/api/v1/semesters?academicYear={Guid.NewGuid()}", Ct);

        planning!.Select(s => s.Id).Should().Equal(_planning.Id);
        other.Should().BeEmpty();
    }

    [Fact]
    public async Task D_25_a_status_filter_that_is_not_a_status_is_422()
    {
        var response = await _data.AsSg().GetAsync("/api/v1/semesters?status=draft", Ct);

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);
    }

    [Fact]
    public async Task D_27_the_detail_carries_an_etag_of_the_semester_id_and_its_row_xmin()
    {
        var response = await _data.AsSg().GetAsync($"/api/v1/semesters/{_setup.Id}", Ct);

        await using var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
        var xmin = await s.ScalarAsync<string>("SELECT xmin::text FROM semester WHERE id = $1", _setup.Id);
        response.Headers.ETag!.Tag.Should().Be($"\"{_setup.Id:N}.{xmin}\"");
        response.Headers.ETag.IsWeak.Should().BeFalse();
    }

    [Fact]
    public async Task D_30_anonymous_is_401_on_every_read()
    {
        var anonymous = _data.Anonymous();

        foreach (var route in new[] { "/api/v1/semesters", $"/api/v1/semesters/{_planning.Id}", $"/api/v1/semesters/{_planning.Id}/weeks" })
        {
            (await anonymous.GetAsync(route, Ct)).StatusCode.Should().Be(HttpStatusCode.Unauthorized, because: route);
        }
    }

    [Fact]
    public async Task D_30_creating_a_semester_needs_the_calendar_role()
    {
        var body = new SemesterCreate(_year.Id, 1, new DateOnly(2026, 9, 28), new DateOnly(2027, 1, 23), []);

        var forbidden = await _data.AsUserWithoutRoles().PostAsJsonAsync("/api/v1/semesters", body, Ct);
        var unauthenticated = await _data.Anonymous().PostAsJsonAsync("/api/v1/semesters", body, Ct);

        await CalendarApiCalls.ExpectProblemAsync(forbidden, HttpStatusCode.Forbidden, "auth.forbidden", Ct);
        unauthenticated.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
