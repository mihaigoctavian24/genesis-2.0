using System.Net;
using System.Text;
using Genesis.Contracts.Calendar;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Genesis.Database.Tests.Calendar;

/// <summary>SRS-CAL-01 over HTTP: creating and listing academic years, unique labels (D-31, F-10), authorization (D-30) and request limits.</summary>
public sealed class SRS_CAL_01_AcademicYearTests(PostgresFixture fixture) : IAsyncLifetime
{
    private CalendarTestData _data = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _data = await CalendarTestData.CreateAsync(fixture, nameof(SRS_CAL_01_AcademicYearTests));

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    [Fact]
    public async Task SRS_CAL_01_sg_creates_a_year_and_gets_201_with_location_and_body()
    {
        var response = await _data.AsSg().PostAsJsonAsync(
            "/api/v1/academic-years", new AcademicYearCreate("2026-2027", new DateOnly(2026, 9, 28), new DateOnly(2027, 9, 30), null, null), Ct);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        response.Headers.Location.Should().NotBeNull();
        var year = await response.Content.ReadFromJsonAsync<AcademicYearDto>(Ct);
        year!.Label.Should().Be("2026-2027");
        response.Headers.Location!.ToString().Should().Contain(year.Id.ToString());
    }

    [Fact]
    public async Task SRS_CAL_01_a_second_year_with_the_label_written_with_an_en_dash_is_409_label_taken()
    {
        await CalendarApiCalls.CreateYearAsync(_data.AsSg(), "2027-2028", new DateOnly(2027, 9, 27), new DateOnly(2028, 9, 30), ct: Ct);

        var response = await _data.AsSg().PostAsJsonAsync(
            "/api/v1/academic-years", new AcademicYearCreate("2027–2028", new DateOnly(2027, 9, 27), new DateOnly(2028, 9, 30), null, null), Ct);

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.Conflict, "calendar.academic_year.label_taken", Ct);
    }

    [Fact]
    public async Task SRS_CAL_01_admin_creates_a_year_too()
    {
        var year = await CalendarApiCalls.CreateYearAsync(_data.AsAdmin(), "2028-2029", new DateOnly(2028, 10, 2), new DateOnly(2029, 9, 30), ct: Ct);

        year.Label.Should().Be("2028-2029");
    }

    [Fact]
    public async Task SRS_CAL_01_a_user_without_roles_is_403_forbidden_and_nothing_is_written()
    {
        var response = await _data.AsUserWithoutRoles().PostAsJsonAsync(
            "/api/v1/academic-years", new AcademicYearCreate("2029-2030", new DateOnly(2029, 10, 1), new DateOnly(2030, 9, 30), null, null), Ct);

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.Forbidden, "auth.forbidden", Ct);
        await using var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
        (await s.ScalarAsync<long>("SELECT count(*) FROM academic_year WHERE label = '2029-2030'")).Should().Be(0);
    }

    [Fact]
    public async Task SRS_CAL_01_anonymous_is_401_on_read_and_write()
    {
        var anonymous = _data.Anonymous();

        (await anonymous.GetAsync("/api/v1/academic-years", Ct)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var write = await anonymous.PostAsJsonAsync(
            "/api/v1/academic-years", new AcademicYearCreate("2030-2031", new DateOnly(2030, 10, 1), new DateOnly(2031, 9, 30), null, null), Ct);
        await CalendarApiCalls.ExpectProblemAsync(write, HttpStatusCode.Unauthorized, "auth.unauthenticated", Ct);
    }

    [Fact]
    public async Task SRS_CAL_01_every_authenticated_user_lists_the_years_newest_first()
    {
        var first = await CalendarApiCalls.CreateYearAsync(_data.AsSg(), "2031-2032", new DateOnly(2031, 10, 1), new DateOnly(2032, 9, 30), ct: Ct);
        var second = await CalendarApiCalls.CreateYearAsync(_data.AsSg(), "2032-2033", new DateOnly(2032, 10, 1), new DateOnly(2033, 9, 30), ct: Ct);
        await OpenForPlanningAsync(first, new DateOnly(2031, 10, 6), new DateOnly(2032, 1, 25));
        await OpenForPlanningAsync(second, new DateOnly(2032, 10, 4), new DateOnly(2033, 1, 23));

        var years = await _data.AsUserWithoutRoles().GetFromJsonAsync<AcademicYearDto[]>("/api/v1/academic-years", Ct);

        years!.Select(y => y.Label).Should().ContainInOrder("2032-2033", "2031-2032");
    }

    // A year is listed for everyone once one of its semesters has left setup (D-24).
    private async Task OpenForPlanningAsync(AcademicYearDto year, DateOnly start, DateOnly end)
    {
        var semester = await CalendarApiCalls.CreateSemesterAsync(_data.AsSg(), new SemesterCreate(year.Id, 1, start, end, []), Ct);
        await using var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
        await s.ExecAsync("UPDATE semester SET status = 'planning' WHERE id = $1", semester.Id);
        await s.CommitAsync();
    }

    [Theory]
    [InlineData("""{"label":"2033-2034","startDate":"2033-10-01","endDate":"2034-09-30","status":"archived"}""")]
    [InlineData("""{"label":"2033-2034","startDate":"2033-10-01","endDate":"2034-09-30","semesters":[{"number":1,"startDate":"2033-10-03","endDate":"2034-01-28","vacations":[],"id":"x"}]}""")]
    public async Task F_15_an_unknown_member_in_the_body_is_400_request_malformed_and_never_201(string json)
    {
        using var content = new StringContent(json, Encoding.UTF8, "application/json");

        var response = await _data.AsSg().PostAsync("/api/v1/academic-years", content, Ct);

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.BadRequest, "request.malformed", Ct);
    }

    [Theory]
    [InlineData("/api/v1/academic-years")]
    [InlineData("/api/v1/semesters")]
    public void V13_every_calendar_write_route_carries_a_64_kilobyte_body_limit(string pattern)
    {
        // The test server has no request-size feature to enforce the limit with, so the route metadata that Kestrel acts on is checked.
        var endpoint = _data.Factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Single(e => e.RoutePattern.RawText == pattern && e.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Contains("POST"));

        endpoint.Metadata.GetMetadata<IRequestSizeLimitMetadata>()!.MaxRequestBodySize.Should().Be(64 * 1024);
    }
}
