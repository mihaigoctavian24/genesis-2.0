using System.Net;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Academic.Public;
using Genesis.Contracts;
using Genesis.Contracts.Academic;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace Genesis.Database.Tests.Academic;

/// <summary>
/// SRS-ACA-04 through the API: courses carry a code, a name, the year and semester, credits and whole weekly hours by activity
/// type; the secretariat of the program's faculty writes them; the administrator, the general secretariat and the secretariat
/// and dean office of the faculty read them, in pages.
/// </summary>
public sealed class SRS_ACA_04_CourseApiTests(PostgresFixture fixture) : IAsyncLifetime
{
    private AcademicTestData _academic = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _academic = await AcademicTestData.CreateAsync(fixture, nameof(SRS_ACA_04_CourseApiTests));

    public async ValueTask DisposeAsync() => await _academic.DisposeAsync();

    private HttpClient Sf1 => _academic.Sf(_academic.F1);

    private static Task<HttpResponseMessage> Send(HttpClient client, HttpMethod method, string uri, object? body = null, string? ifMatch = null, string? ifNoneMatch = null) =>
        AcademicTestData.SendAsync(client, method, uri, body, ifMatch, ifNoneMatch);

    private static CourseCreate Body(Guid program, string code, IReadOnlyDictionary<string, decimal>? hours = null, int ects = 5, int semester = 1, int year = 1) =>
        new(program, code, "Economie", year, semester, ects, hours ?? new Dictionary<string, decimal> { ["lecture"] = 2, ["seminar"] = 1 });

    [Fact]
    public async Task SRS_ACA_04_a_course_is_created_with_its_hours_and_read_back_with_its_tag()
    {
        var (program, _) = await _academic.CreateProgramAsync();

        using var response = await Send(
            Sf1,
            HttpMethod.Post,
            "/api/v1/courses",
            Body(program.Id, "IE1101", new Dictionary<string, decimal> { ["lecture"] = 2, ["seminar"] = 1, ["project"] = 1 }) with { NameEn = "Economics", IsOptional = true });

        var course = await AcademicTestData.ReadAsync<CourseDto>(response);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        course.Should().Match<CourseDto>(c => c.Code == "IE1101" && c.NameEn == "Economics" && c.IsOptional && c.Ects == 5 && c.OwnerProgramId == program.Id);
        course.NominalWeeklyHours.Should().Equal(new Dictionary<string, int> { ["lecture"] = 2, ["project"] = 1, ["seminar"] = 1 });

        using var read = await Send(_academic.Data.Client("general_secretariat"), HttpMethod.Get, $"/api/v1/courses/{course.Id}");
        (await AcademicTestData.ReadAsync<CourseDto>(read)).Should().BeEquivalentTo(course);
        AcademicTestData.TagOf(read).Should().Be(AcademicTestData.TagOf(response));
        (await Send(_academic.Data.Client("general_secretariat"), HttpMethod.Get, $"/api/v1/courses/{course.Id}", ifNoneMatch: AcademicTestData.TagOf(read))).StatusCode.Should().Be(HttpStatusCode.NotModified);
    }

    [Fact]
    public async Task SRS_ACA_04_a_code_is_unique_within_the_program_only()
    {
        var (a, _) = await _academic.CreateProgramAsync();
        var (b, _) = await _academic.CreateProgramAsync();
        await _academic.CreateCourseAsync(a.Id, "DUP1");

        await CalendarApiCalls.ExpectProblemAsync(
            await Send(Sf1, HttpMethod.Post, "/api/v1/courses", Body(a.Id, "DUP1")),
            HttpStatusCode.Conflict,
            "academic.course.duplicate",
            Ct);
        (await Send(Sf1, HttpMethod.Post, "/api/v1/courses", Body(b.Id, "DUP1"))).StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Theory]
    [InlineData(31, 1, 1, "ects")]
    [InlineData(-1, 1, 1, "ects")]
    [InlineData(5, 3, 1, "semesterNo")]
    [InlineData(5, 0, 1, "semesterNo")]
    [InlineData(5, 1, 7, "studyYear")]
    [InlineData(5, 1, 0, "studyYear")]
    public async Task SRS_ACA_04_credits_semester_and_year_outside_their_range_are_422(int ects, int semester, int year, string field)
    {
        var (program, _) = await _academic.CreateProgramAsync();

        var problem = await CalendarApiCalls.ExpectProblemAsync(
            await Send(Sf1, HttpMethod.Post, "/api/v1/courses", Body(program.Id, _academic.NextUpperCode(), ects: ects, semester: semester, year: year)),
            HttpStatusCode.UnprocessableEntity,
            "validation.failed",
            Ct);

        problem.Errors!.Keys.Should().Contain(field);
    }

    [Theory]
    [InlineData("lecture", -1)]
    [InlineData("lecture", 2.5)]
    [InlineData("seminar", 41)]
    [InlineData("exam", 1)]
    public async Task SRS_ACA_04_weekly_hours_that_are_negative_fractional_too_large_or_of_an_unknown_type_are_422(string key, decimal value)
    {
        var (program, _) = await _academic.CreateProgramAsync();

        var problem = await CalendarApiCalls.ExpectProblemAsync(
            await Send(Sf1, HttpMethod.Post, "/api/v1/courses", Body(program.Id, _academic.NextUpperCode(), new Dictionary<string, decimal> { [key] = value })),
            HttpStatusCode.UnprocessableEntity,
            "validation.failed",
            Ct);

        problem.Errors!.Keys.Should().Contain("nominalWeeklyHours");
    }

    [Fact]
    public async Task SRS_ACA_04_the_weekly_hours_are_required_and_an_empty_object_is_a_course_without_taught_hours()
    {
        var (program, _) = await _academic.CreateProgramAsync();

        // An absent hours object, like an explicit null, is a malformed body.
        await CalendarApiCalls.ExpectProblemAsync(
            await Send(Sf1, HttpMethod.Post, "/api/v1/courses", new { ownerProgramId = program.Id, code = "NOHRS", name = "Fără ore", studyYear = 1, semesterNo = 1, ects = 3 }),
            HttpStatusCode.BadRequest,
            "request.malformed",
            Ct);
        await CalendarApiCalls.ExpectProblemAsync(
            await Send(Sf1, HttpMethod.Post, "/api/v1/courses", new { ownerProgramId = program.Id, code = "NOHRS", name = "Fără ore", studyYear = 1, semesterNo = 1, ects = 3, nominalWeeklyHours = (object?)null }),
            HttpStatusCode.BadRequest,
            "request.malformed",
            Ct);

        using var empty = await Send(Sf1, HttpMethod.Post, "/api/v1/courses", Body(program.Id, "EMPTY", new Dictionary<string, decimal>()));
        (await AcademicTestData.ReadAsync<CourseDto>(empty)).NominalWeeklyHours.Should().BeEmpty();
    }

    [Fact]
    public async Task SRS_ACA_04_an_unknown_program_or_department_is_422_and_the_other_facultys_secretariat_is_403()
    {
        var (program, _) = await _academic.CreateProgramAsync();

        var unknownProgram = await CalendarApiCalls.ExpectProblemAsync(
            await Send(Sf1, HttpMethod.Post, "/api/v1/courses", Body(Guid.CreateVersion7(), "X1")),
            HttpStatusCode.UnprocessableEntity,
            "validation.failed",
            Ct);
        unknownProgram.Errors!.Keys.Should().Contain("ownerProgramId");
        var unknownDepartment = await CalendarApiCalls.ExpectProblemAsync(
            await Send(Sf1, HttpMethod.Post, "/api/v1/courses", Body(program.Id, "X2") with { DepartmentId = Guid.CreateVersion7() }),
            HttpStatusCode.UnprocessableEntity,
            "validation.failed",
            Ct);
        unknownDepartment.Errors!.Keys.Should().Contain("departmentId");

        foreach (var client in new[] { _academic.Sf(_academic.F2), _academic.Data.AsSg(), _academic.Data.AsAdmin(), _academic.Dean(_academic.F1), _academic.Data.AsTeacher() })
        {
            await CalendarApiCalls.ExpectProblemAsync(await Send(client, HttpMethod.Post, "/api/v1/courses", Body(program.Id, "X3")), HttpStatusCode.Forbidden, "auth.forbidden", Ct);
        }
    }

    [Fact]
    public async Task SRS_ACA_04_a_course_is_changed_with_its_tag_by_the_secretariat_of_its_own_faculty()
    {
        var (program, _) = await _academic.CreateProgramAsync();
        var (department, _) = (await AcademicTestData.ReadAsync<DepartmentDto>(await Send(_academic.Data.AsSg(), HttpMethod.Post, "/api/v1/departments", new DepartmentCreate(_academic.NextUpperCode(), "Dept"))), 0);
        var (course, tag) = await _academic.CreateCourseAsync(program.Id, "CH1");
        var uri = $"/api/v1/courses/{course.Id}";

        await CalendarApiCalls.ExpectProblemAsync(await Send(_academic.Sf(_academic.F2), HttpMethod.Patch, uri, new CoursePatch(Ects: 6), tag), HttpStatusCode.Forbidden, "auth.forbidden", Ct);
        await CalendarApiCalls.ExpectProblemAsync(await Send(Sf1, HttpMethod.Patch, uri, new CoursePatch(Ects: 6)), HttpStatusCode.PreconditionRequired, "concurrency.precondition_required", Ct);

        using var changed = await Send(
            Sf1,
            HttpMethod.Patch,
            uri,
            new CoursePatch(Name: "Nou", Ects: 6, SemesterNo: 2, NominalWeeklyHours: new Dictionary<string, decimal> { ["lab"] = 2 }, DepartmentId: department.Id),
            tag);
        var dto = await AcademicTestData.ReadAsync<CourseDto>(changed);
        dto.Should().Match<CourseDto>(c => c.Name == "Nou" && c.Ects == 6 && c.SemesterNo == 2 && c.DepartmentId == department.Id && c.Code == "CH1");
        dto.NominalWeeklyHours.Should().Equal(new Dictionary<string, int> { ["lab"] = 2 });

        await CalendarApiCalls.ExpectProblemAsync(await Send(Sf1, HttpMethod.Patch, uri, new CoursePatch(Ects: 7), tag), HttpStatusCode.PreconditionFailed, "concurrency.precondition_failed", Ct);
        using var cleared = await Send(Sf1, HttpMethod.Patch, uri, new CoursePatch(ClearDepartment: true), AcademicTestData.TagOf(changed));
        (await AcademicTestData.ReadAsync<CourseDto>(cleared)).DepartmentId.Should().BeNull();
        var invalid = await CalendarApiCalls.ExpectProblemAsync(await Send(Sf1, HttpMethod.Patch, uri, new CoursePatch(Ects: 99), "*"), HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);
        invalid.Errors!.Keys.Should().Contain("ects");
    }

    [Fact]
    public async Task SRS_ACA_04_the_list_pages_by_year_semester_and_code_and_filters_without_a_cache()
    {
        var (program, _) = await _academic.CreateProgramAsync();
        foreach (var (code, year, semester, name) in new[]
                 {
                     ("B2", 1, 1, "Matematică"), ("A1", 1, 1, "Economie"), ("C3", 1, 2, "Drept"), ("D4", 2, 1, "Statistică economică"), ("E5", 2, 2, "Contabilitate"),
                 })
        {
            await _academic.CreateCourseAsync(program.Id, code, year, semester, name);
        }

        var reader = _academic.Data.Client("general_secretariat");
        string[] Codes(Page<CourseDto> page) => [.. page.Items.Select(c => c.Code)];
        async Task<Page<CourseDto>> Page(string query) => (await reader.GetFromJsonAsync<Page<CourseDto>>($"/api/v1/courses?program={program.Id}&{query}", Ct))!;

        Codes(await Page("limit=100")).Should().Equal("A1", "B2", "C3", "D4", "E5");
        Codes(await Page("studyYear=2")).Should().Equal("D4", "E5");
        Codes(await Page("studyYear=1&semesterNo=2")).Should().Equal("C3");
        Codes(await Page("q=economi")).Should().Equal("A1", "D4");
        Codes(await Page("q=b2")).Should().Equal("B2");
        Codes(await Page("q=%25")).Should().BeEmpty("a percent sign in the text is not a wildcard");

        var seen = new List<string>();
        string? cursor = null;
        var pages = 0;
        do
        {
            var page = await Page("limit=2" + (cursor is null ? string.Empty : "&cursor=" + Uri.EscapeDataString(cursor)));
            seen.AddRange(Codes(page));
            page.HasMore.Should().Be(page.NextCursor is not null);
            cursor = page.NextCursor;
            pages++;
        }
        while (cursor is not null);

        seen.Should().Equal("A1", "B2", "C3", "D4", "E5");
        pages.Should().Be(3);
    }

    [Fact]
    public async Task SRS_ACA_04_a_cursor_or_a_parameter_that_is_not_valid_is_400()
    {
        var reader = _academic.Data.AsAdmin();

        foreach (var query in new[] { "cursor=garbage", "limit=0", "limit=201", "studyYear=9", "semesterNo=3", "q=" + new string('x', 101) })
        {
            await CalendarApiCalls.ExpectProblemAsync(await Send(reader, HttpMethod.Get, "/api/v1/courses?" + query), HttpStatusCode.BadRequest, "request.malformed", Ct);
        }
    }

    [Fact]
    public async Task SRS_ACA_04_each_role_reads_the_courses_of_its_own_faculties_only()
    {
        var (own, _) = await _academic.CreateProgramAsync(_academic.F1);
        var (foreign, _) = await _academic.CreateProgramAsync(_academic.F2);
        var (mine, _) = await _academic.CreateCourseAsync(own.Id, "OWN1");
        var (theirs, _) = await _academic.CreateCourseAsync(foreign.Id, "FOR1");

        async Task<Guid[]> Ids(HttpClient client) => [.. (await client.GetFromJsonAsync<Page<CourseDto>>("/api/v1/courses?limit=200", Ct))!.Items.Select(c => c.Id)];

        (await Ids(_academic.Data.AsAdmin())).Should().Contain([mine.Id, theirs.Id]);
        (await Ids(_academic.Data.AsSg())).Should().Contain([mine.Id, theirs.Id]);
        (await Ids(_academic.Sf(_academic.F1))).Should().Contain(mine.Id).And.NotContain(theirs.Id);
        (await Ids(_academic.Dean(_academic.F2))).Should().Contain(theirs.Id).And.NotContain(mine.Id);

        (await Send(_academic.Sf(_academic.F1), HttpMethod.Get, $"/api/v1/courses/{mine.Id}")).StatusCode.Should().Be(HttpStatusCode.OK);
        await CalendarApiCalls.ExpectProblemAsync(await Send(_academic.Sf(_academic.F1), HttpMethod.Get, $"/api/v1/courses/{theirs.Id}"), HttpStatusCode.NotFound, "resource.not_found", Ct);
        foreach (var client in new[] { _academic.Data.AsTeacher(), _academic.Data.AsStudent() })
        {
            await CalendarApiCalls.ExpectProblemAsync(await Send(client, HttpMethod.Get, "/api/v1/courses"), HttpStatusCode.Forbidden, "auth.forbidden", Ct);
        }
    }

    [Fact]
    public async Task SRS_ACA_04_the_curriculum_port_finds_a_course_a_program_and_a_department_by_natural_key_in_the_callers_scope()
    {
        var (program, _) = await _academic.CreateProgramAsync(code: "PORTP");
        var (course, _) = await _academic.CreateCourseAsync(program.Id, "PORT1");
        var department = await AcademicTestData.ReadAsync<DepartmentDto>(await Send(_academic.Data.AsSg(), HttpMethod.Post, "/api/v1/departments", new DepartmentCreate("PORTD", "Port")));

        using var services = _academic.Data.Factory.Services.CreateScope();
        var curriculum = services.ServiceProvider.GetRequiredService<ICurriculumService>();
        var unitOfWork = services.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await using var scope = await unitOfWork.BeginAsync(new RlsContext(_academic.Data.Actor, [], ["general_secretariat"], "api"), Ct);

        (await curriculum.FindCourseAsync(scope, program.Id, "PORT1", Ct))!.Course.Id.Should().Be(course.Id);
        (await curriculum.FindCourseAsync(scope, program.Id, "NOPE", Ct)).Should().BeNull();
        (await curriculum.FindProgramByCodeAsync(scope, _academic.F1, "PORTP", Ct))!.Program.Id.Should().Be(program.Id);
        (await curriculum.FindProgramByCodeAsync(scope, _academic.F2, "PORTP", Ct)).Should().BeNull();
        (await curriculum.FindDepartmentByCodeAsync(scope, "PORTD", Ct))!.Department.Id.Should().Be(department.Id);
        (await curriculum.FindDepartmentByCodeAsync(scope, "NOPE", Ct)).Should().BeNull();
    }
}
