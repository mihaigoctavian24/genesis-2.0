using System.Net;
using Genesis.Contracts.Academic;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Academic;

/// <summary>
/// SRS-ACA-01 through the API: administrators create faculties and, with the general secretariat, change them and manage
/// departments, all in a second-factor session; the codes are unique; everyone signed in reads, and the reads are conditional
/// and served from the reference cache until a write drops it.
/// </summary>
public sealed class SRS_ACA_01_FacultyDepartmentApiTests(PostgresFixture fixture) : IAsyncLifetime
{
    private AcademicTestData _academic = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _academic = await AcademicTestData.CreateAsync(fixture, nameof(SRS_ACA_01_FacultyDepartmentApiTests));

    public async ValueTask DisposeAsync() => await _academic.DisposeAsync();

    private HttpClient Admin => _academic.Data.AsAdmin();

    private HttpClient Sg => _academic.Data.AsSg();

    private static Task<HttpResponseMessage> Send(HttpClient client, HttpMethod method, string uri, object? body = null, string? ifMatch = null, string? ifNoneMatch = null) =>
        AcademicTestData.SendAsync(client, method, uri, body, ifMatch, ifNoneMatch);

    [Fact]
    public async Task SRS_ACA_01_an_administrator_creates_a_faculty_with_its_tag_and_everyone_reads_it_by_short_code()
    {
        var code = _academic.NextUpperCode();

        using var response = await Send(Admin, HttpMethod.Post, "/api/v1/faculties", new FacultyCreate(code, "Facultatea de Informatică", "#12AB34", "Computer Science", _academic.Scenario.Building));

        response.StatusCode.Should().Be(HttpStatusCode.Created, because: await response.Content.ReadAsStringAsync(Ct));
        response.Headers.ETag.Should().NotBeNull();
        var created = (await response.Content.ReadFromJsonAsync<FacultyDto>(Ct))!;
        created.Should().Match<FacultyDto>(f => f.ShortCode == code && f.IsActive && f.NameEn == "Computer Science" && f.HomeBuildingId == _academic.Scenario.Building);

        foreach (var client in new[] { _academic.Data.AsStudent(), _academic.Data.AsTeacher(), _academic.Data.AsUserWithoutRoles() })
        {
            (await client.GetFromJsonAsync<FacultyDto[]>("/api/v1/faculties", Ct))!.Should().Contain(f => f.Id == created.Id);
        }
    }

    [Fact]
    public async Task SRS_ACA_01_only_an_administrator_creates_a_faculty_and_only_with_a_second_factor()
    {
        var body = new FacultyCreate(_academic.NextUpperCode(), "Facultate", "#112233");

        foreach (var client in new[] { _academic.Data.AsSg(), _academic.Data.AsSf(), _academic.Data.AsTeacher(), _academic.Data.AsStudent() })
        {
            await CalendarApiCalls.ExpectProblemAsync(await Send(client, HttpMethod.Post, "/api/v1/faculties", body), HttpStatusCode.Forbidden, "auth.forbidden", Ct);
        }

        await CalendarApiCalls.ExpectProblemAsync(
            await Send(_academic.Data.Client("admin", "aal1"), HttpMethod.Post, "/api/v1/faculties", body),
            HttpStatusCode.Forbidden,
            "auth.mfa_required",
            Ct);
        await CalendarApiCalls.ExpectProblemAsync(await Send(_academic.Data.Anonymous(), HttpMethod.Post, "/api/v1/faculties", body), HttpStatusCode.Unauthorized, "auth.unauthenticated", Ct);
    }

    [Theory]
    [InlineData("fi", "#112233", "shortCode")]
    [InlineData("1FI", "#112233", "shortCode")]
    [InlineData("ABCDEFGHIJKLMNOPQ", "#112233", "shortCode")]
    [InlineData("OK", "red", "color")]
    [InlineData("OK", "#12345", "color")]
    public async Task SRS_ACA_01_a_short_code_or_colour_outside_the_pattern_is_422(string code, string color, string field)
    {
        var problem = await CalendarApiCalls.ExpectProblemAsync(
            await Send(Admin, HttpMethod.Post, "/api/v1/faculties", new FacultyCreate(code, "Facultate", color)),
            HttpStatusCode.UnprocessableEntity,
            "validation.failed",
            Ct);

        problem.Errors!.Keys.Should().Contain(field);
    }

    [Fact]
    public async Task SRS_ACA_01_a_short_code_already_used_is_409_and_an_unknown_building_is_422()
    {
        var (first, _) = await _academic.CreateFacultyAsync();

        await CalendarApiCalls.ExpectProblemAsync(
            await Send(Admin, HttpMethod.Post, "/api/v1/faculties", new FacultyCreate(first.ShortCode, "Alta", "#445566")),
            HttpStatusCode.Conflict,
            "academic.faculty.duplicate",
            Ct);

        var problem = await CalendarApiCalls.ExpectProblemAsync(
            await Send(Admin, HttpMethod.Post, "/api/v1/faculties", new FacultyCreate(_academic.NextUpperCode(), "Alta", "#445566", HomeBuildingId: Guid.CreateVersion7())),
            HttpStatusCode.UnprocessableEntity,
            "validation.failed",
            Ct);
        problem.Errors!.Keys.Should().Contain("homeBuildingId");
    }

    [Fact]
    public async Task SRS_ACA_01_the_general_secretariat_and_administrators_change_a_faculty_with_its_tag_and_a_faculty_secretariat_cannot()
    {
        var (faculty, tag) = await _academic.CreateFacultyAsync();

        using var renamed = await Send(Sg, HttpMethod.Patch, $"/api/v1/faculties/{faculty.Id}", new FacultyPatch(Name: "Nou", Color: "#AABBCC"), tag);
        var dto = await AcademicTestData.ReadAsync<FacultyDto>(renamed);
        dto.Should().Match<FacultyDto>(f => f.Name == "Nou" && f.Color == "#AABBCC" && f.ShortCode == faculty.ShortCode);
        AcademicTestData.TagOf(renamed).Should().NotBe(tag);

        using var deactivated = await Send(Admin, HttpMethod.Patch, $"/api/v1/faculties/{faculty.Id}", new FacultyPatch(IsActive: false), AcademicTestData.TagOf(renamed));
        (await AcademicTestData.ReadAsync<FacultyDto>(deactivated)).IsActive.Should().BeFalse();

        await CalendarApiCalls.ExpectProblemAsync(
            await Send(_academic.Data.AsSf(), HttpMethod.Patch, $"/api/v1/faculties/{faculty.Id}", new FacultyPatch(Name: "X"), "*"),
            HttpStatusCode.Forbidden,
            "auth.forbidden",
            Ct);
    }

    [Fact]
    public async Task SRS_ACA_01_a_change_without_a_tag_is_428_with_a_stale_one_412_and_the_tag_of_the_list_is_accepted()
    {
        var (faculty, tag) = await _academic.CreateFacultyAsync();
        var uri = $"/api/v1/faculties/{faculty.Id}";

        await CalendarApiCalls.ExpectProblemAsync(await Send(Sg, HttpMethod.Patch, uri, new FacultyPatch(Name: "A")), HttpStatusCode.PreconditionRequired, "concurrency.precondition_required", Ct);
        (await Send(Sg, HttpMethod.Patch, uri, new FacultyPatch(Name: "A"), tag)).StatusCode.Should().Be(HttpStatusCode.OK);
        await CalendarApiCalls.ExpectProblemAsync(await Send(Sg, HttpMethod.Patch, uri, new FacultyPatch(Name: "B"), tag), HttpStatusCode.PreconditionFailed, "concurrency.precondition_failed", Ct);

        using var list = await Send(Sg, HttpMethod.Get, "/api/v1/faculties");
        (await Send(Sg, HttpMethod.Patch, uri, new FacultyPatch(Name: "C"), AcademicTestData.TagOf(list))).StatusCode.Should().Be(HttpStatusCode.OK);

        await CalendarApiCalls.ExpectProblemAsync(
            await Send(Sg, HttpMethod.Patch, $"/api/v1/faculties/{Guid.CreateVersion7()}", new FacultyPatch(Name: "D"), "*"),
            HttpStatusCode.NotFound,
            "resource.not_found",
            Ct);
    }

    [Fact]
    public async Task SRS_ACA_01_the_list_answers_304_to_its_tag_and_a_write_gives_a_new_tag_and_the_new_value()
    {
        var client = _academic.Data.AsUserWithoutRoles();
        using var first = await Send(client, HttpMethod.Get, "/api/v1/faculties");
        var tag = AcademicTestData.TagOf(first);

        using var same = await Send(client, HttpMethod.Get, "/api/v1/faculties", ifNoneMatch: tag);
        same.StatusCode.Should().Be(HttpStatusCode.NotModified);

        var (faculty, rowTag) = await _academic.CreateFacultyAsync();
        await Send(Sg, HttpMethod.Patch, $"/api/v1/faculties/{faculty.Id}", new FacultyPatch(Name: "Redenumită"), rowTag);
        _academic.AdvanceClock();

        using var after = await Send(client, HttpMethod.Get, "/api/v1/faculties", ifNoneMatch: tag);
        after.StatusCode.Should().Be(HttpStatusCode.OK);
        AcademicTestData.TagOf(after).Should().NotBe(tag);
        (await after.Content.ReadFromJsonAsync<FacultyDto[]>(Ct))!.Should().Contain(f => f.Id == faculty.Id && f.Name == "Redenumită");
    }

    [Fact]
    public async Task SRS_ACA_01_departments_are_created_by_administrators_and_the_general_secretariat_with_a_unique_code()
    {
        var code = _academic.NextUpperCode();

        using var created = await Send(Sg, HttpMethod.Post, "/api/v1/departments", new DepartmentCreate(code, "Departamentul de Informatică", "Computer Science Dept", _academic.F1));
        var department = await AcademicTestData.ReadAsync<DepartmentDto>(created);
        department.Should().Match<DepartmentDto>(d => d.Code == code && d.HomeFacultyId == _academic.F1 && d.IsActive);

        (await Send(Admin, HttpMethod.Post, "/api/v1/departments", new DepartmentCreate(_academic.NextUpperCode(), "Altul"))).StatusCode.Should().Be(HttpStatusCode.Created);
        await CalendarApiCalls.ExpectProblemAsync(
            await Send(Admin, HttpMethod.Post, "/api/v1/departments", new DepartmentCreate(code, "Duplicat")),
            HttpStatusCode.Conflict,
            "academic.department.duplicate",
            Ct);
        await CalendarApiCalls.ExpectProblemAsync(
            await Send(_academic.Data.AsSf(), HttpMethod.Post, "/api/v1/departments", new DepartmentCreate(_academic.NextUpperCode(), "Interzis")),
            HttpStatusCode.Forbidden,
            "auth.forbidden",
            Ct);
        var invalid = await CalendarApiCalls.ExpectProblemAsync(
            await Send(Sg, HttpMethod.Post, "/api/v1/departments", new DepartmentCreate("lower", "Cod greșit")),
            HttpStatusCode.UnprocessableEntity,
            "validation.failed",
            Ct);
        invalid.Errors!.Keys.Should().Contain("code");
        var unknownFaculty = await CalendarApiCalls.ExpectProblemAsync(
            await Send(Sg, HttpMethod.Post, "/api/v1/departments", new DepartmentCreate(_academic.NextUpperCode(), "Fără facultate", HomeFacultyId: Guid.CreateVersion7())),
            HttpStatusCode.UnprocessableEntity,
            "validation.failed",
            Ct);
        unknownFaculty.Errors!.Keys.Should().Contain("homeFacultyId");
    }

    [Fact]
    public async Task SRS_ACA_01_departments_are_filtered_by_host_faculty_and_activity_changed_and_never_deleted()
    {
        var host = await _academic.CreateFacultyAsync();
        var inHost = await AcademicTestData.ReadAsync<DepartmentDto>(await Send(Sg, HttpMethod.Post, "/api/v1/departments", new DepartmentCreate(_academic.NextUpperCode(), "În gazdă", HomeFacultyId: host.Faculty.Id)));
        var elsewhere = await AcademicTestData.ReadAsync<DepartmentDto>(await Send(Sg, HttpMethod.Post, "/api/v1/departments", new DepartmentCreate(_academic.NextUpperCode(), "Altundeva")));

        var byFaculty = (await Sg.GetFromJsonAsync<DepartmentDto[]>($"/api/v1/departments?faculty={host.Faculty.Id}", Ct))!;
        byFaculty.Select(d => d.Id).Should().Equal(inHost.Id);

        using var patched = await Send(Sg, HttpMethod.Patch, $"/api/v1/departments/{elsewhere.Id}", new DepartmentPatch(Name: "Nou", IsActive: false), "*");
        (await AcademicTestData.ReadAsync<DepartmentDto>(patched)).Should().Match<DepartmentDto>(d => d.Name == "Nou" && !d.IsActive && d.Code == elsewhere.Code);

        _academic.AdvanceClock();
        (await Sg.GetFromJsonAsync<DepartmentDto[]>("/api/v1/departments?active=false", Ct))!.Select(d => d.Id).Should().Contain(elsewhere.Id).And.NotContain(inHost.Id);
        (await Sg.GetFromJsonAsync<DepartmentDto[]>("/api/v1/departments?active=true", Ct))!.Select(d => d.Id).Should().Contain(inHost.Id).And.NotContain(elsewhere.Id);

        using var delete = await Send(Sg, HttpMethod.Delete, $"/api/v1/departments/{inHost.Id}");
        delete.StatusCode.Should().Be(HttpStatusCode.MethodNotAllowed);
    }

    [Fact]
    public async Task SRS_ACA_01_a_created_faculty_or_department_is_located_at_its_own_uri()
    {
        using var faculty = await Send(Admin, HttpMethod.Post, "/api/v1/faculties", new FacultyCreate(_academic.NextUpperCode(), "Locată", "#123456"));
        var created = await AcademicTestData.ReadAsync<FacultyDto>(faculty);
        faculty.Headers.Location!.ToString().Should().EndWith($"/api/v1/faculties/{created.Id}");

        using var department = await Send(Sg, HttpMethod.Post, "/api/v1/departments", new DepartmentCreate(_academic.NextUpperCode(), "Locat"));
        var dept = await AcademicTestData.ReadAsync<DepartmentDto>(department);
        department.Headers.Location!.ToString().Should().EndWith($"/api/v1/departments/{dept.Id}");
    }

    [Fact]
    public async Task SRS_ACA_01_the_main_building_of_a_faculty_and_the_host_faculty_of_a_department_can_be_cleared()
    {
        using var faculty = await Send(Admin, HttpMethod.Post, "/api/v1/faculties", new FacultyCreate(_academic.NextUpperCode(), "Cu clădire", "#654321", HomeBuildingId: _academic.Scenario.Building));
        var created = await AcademicTestData.ReadAsync<FacultyDto>(faculty);
        created.HomeBuildingId.Should().Be(_academic.Scenario.Building);

        await CalendarApiCalls.ExpectProblemAsync(
            await Send(Admin, HttpMethod.Patch, $"/api/v1/faculties/{created.Id}", new FacultyPatch(HomeBuildingId: _academic.Scenario.Building, ClearHomeBuilding: true), "*"),
            HttpStatusCode.UnprocessableEntity,
            "validation.failed",
            Ct);
        using var cleared = await Send(Admin, HttpMethod.Patch, $"/api/v1/faculties/{created.Id}", new FacultyPatch(ClearHomeBuilding: true), "*");
        (await AcademicTestData.ReadAsync<FacultyDto>(cleared)).HomeBuildingId.Should().BeNull();

        var dept = await AcademicTestData.ReadAsync<DepartmentDto>(await Send(Sg, HttpMethod.Post, "/api/v1/departments", new DepartmentCreate(_academic.NextUpperCode(), "Găzduit", HomeFacultyId: created.Id)));
        dept.HomeFacultyId.Should().Be(created.Id);
        using var free = await Send(Sg, HttpMethod.Patch, $"/api/v1/departments/{dept.Id}", new DepartmentPatch(ClearHomeFaculty: true), "*");
        (await AcademicTestData.ReadAsync<DepartmentDto>(free)).HomeFacultyId.Should().BeNull();
    }
}
