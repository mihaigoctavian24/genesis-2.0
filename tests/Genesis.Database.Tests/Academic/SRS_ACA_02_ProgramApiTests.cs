using System.Net;
using Genesis.Contracts.Academic;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Academic;

/// <summary>
/// SRS-ACA-02 through the API: the secretariat of a faculty creates and changes its programs, each with a time grid and a
/// calendar mode; another faculty's secretariat, the general secretariat and administrators cannot; everyone signed in reads.
/// </summary>
public sealed class SRS_ACA_02_ProgramApiTests(PostgresFixture fixture) : IAsyncLifetime
{
    private AcademicTestData _academic = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _academic = await AcademicTestData.CreateAsync(fixture, nameof(SRS_ACA_02_ProgramApiTests));

    public async ValueTask DisposeAsync() => await _academic.DisposeAsync();

    private ProgramCreate Body(Guid faculty, string? code = null, string calendarMode = "standard", Guid? timeGrid = null) =>
        new(faculty, code ?? _academic.NextUpperCode(), "Informatică economică", "bachelor", "ro", "full_time", calendarMode, timeGrid ?? _academic.TimeGrid, 3);

    private static Task<HttpResponseMessage> Send(HttpClient client, HttpMethod method, string uri, object? body = null, string? ifMatch = null, string? ifNoneMatch = null) =>
        AcademicTestData.SendAsync(client, method, uri, body, ifMatch, ifNoneMatch);

    [Fact]
    public async Task SRS_ACA_02_the_secretariat_of_the_faculty_creates_a_program_with_its_time_grid_and_calendar_mode()
    {
        using var response = await Send(_academic.Sf(_academic.F1), HttpMethod.Post, "/api/v1/programs", Body(_academic.F1, calendarMode: "modular"));

        var program = await AcademicTestData.ReadAsync<ProgramDto>(response);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        response.Headers.ETag.Should().NotBeNull();
        program.Should().Match<ProgramDto>(p => p.FacultyId == _academic.F1 && p.TimeGridId == _academic.TimeGrid && p.CalendarMode == "modular" && p.IsActive && p.DurationYears == 3);
    }

    [Fact]
    public async Task SRS_ACA_02_the_secretariat_of_another_faculty_the_general_secretariat_and_administrators_are_refused()
    {
        foreach (var client in new[] { _academic.Sf(_academic.F2), _academic.Data.AsSg(), _academic.Data.AsAdmin(), _academic.Dean(_academic.F1), _academic.Data.AsTeacher() })
        {
            await CalendarApiCalls.ExpectProblemAsync(
                await Send(client, HttpMethod.Post, "/api/v1/programs", Body(_academic.F1)),
                HttpStatusCode.Forbidden,
                "auth.forbidden",
                Ct);
        }

        // A faculty secretariat that holds no faculty at all is refused as well.
        await CalendarApiCalls.ExpectProblemAsync(
            await Send(_academic.Data.AsSf(), HttpMethod.Post, "/api/v1/programs", Body(_academic.F1)),
            HttpStatusCode.Forbidden,
            "auth.forbidden",
            Ct);
    }

    [Fact]
    public async Task SRS_ACA_02_an_unknown_time_grid_or_faculty_is_422_naming_the_field()
    {
        var timeGrid = await CalendarApiCalls.ExpectProblemAsync(
            await Send(_academic.Sf(_academic.F1), HttpMethod.Post, "/api/v1/programs", Body(_academic.F1, timeGrid: Guid.CreateVersion7())),
            HttpStatusCode.UnprocessableEntity,
            "validation.failed",
            Ct);
        timeGrid.Errors!.Keys.Should().Contain("timeGridId");
        timeGrid.Detail.Should().NotContainAny("program_time_grid_fk", "genesis.");

        var other = Guid.CreateVersion7();
        await CalendarApiCalls.ExpectProblemAsync(
            await Send(_academic.Sf(other), HttpMethod.Post, "/api/v1/programs", Body(other)),
            HttpStatusCode.UnprocessableEntity,
            "validation.failed",
            Ct);
    }

    [Theory]
    [InlineData("calendarMode", "weekly")]
    [InlineData("cycle", "licence")]
    [InlineData("language", "xx")]
    [InlineData("studyForm", "evening")]
    [InlineData("durationYears", "7")]
    [InlineData("durationYears", "0")]
    [InlineData("code", "")]
    public async Task SRS_ACA_02_a_value_outside_its_set_is_422(string field, string value)
    {
        var program = Body(_academic.F1);
        program = field switch
        {
            "calendarMode" => program with { CalendarMode = value },
            "cycle" => program with { Cycle = value },
            "language" => program with { Language = value },
            "studyForm" => program with { StudyForm = value },
            "durationYears" => program with { DurationYears = int.Parse(value, System.Globalization.CultureInfo.InvariantCulture) },
            _ => program with { Code = value },
        };

        var problem = await CalendarApiCalls.ExpectProblemAsync(
            await Send(_academic.Sf(_academic.F1), HttpMethod.Post, "/api/v1/programs", program),
            HttpStatusCode.UnprocessableEntity,
            "validation.failed",
            Ct);

        problem.Errors!.Keys.Should().Contain(field);
    }

    [Fact]
    public async Task SRS_ACA_02_a_code_is_unique_within_the_faculty_only()
    {
        var code = _academic.NextUpperCode();
        (await Send(_academic.Sf(_academic.F1), HttpMethod.Post, "/api/v1/programs", Body(_academic.F1, code))).StatusCode.Should().Be(HttpStatusCode.Created);

        await CalendarApiCalls.ExpectProblemAsync(
            await Send(_academic.Sf(_academic.F1), HttpMethod.Post, "/api/v1/programs", Body(_academic.F1, code)),
            HttpStatusCode.Conflict,
            "academic.program.duplicate",
            Ct);
        (await Send(_academic.Sf(_academic.F2), HttpMethod.Post, "/api/v1/programs", Body(_academic.F2, code))).StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task SRS_ACA_02_a_program_is_changed_by_its_own_secretariat_with_its_tag_and_deactivated_never_deleted()
    {
        var (program, tag) = await _academic.CreateProgramAsync();
        var uri = $"/api/v1/programs/{program.Id}";

        await CalendarApiCalls.ExpectProblemAsync(await Send(_academic.Sf(_academic.F2), HttpMethod.Patch, uri, new ProgramPatch(Name: "X"), tag), HttpStatusCode.Forbidden, "auth.forbidden", Ct);
        await CalendarApiCalls.ExpectProblemAsync(await Send(_academic.Sf(_academic.F1), HttpMethod.Patch, uri, new ProgramPatch(Name: "X")), HttpStatusCode.PreconditionRequired, "concurrency.precondition_required", Ct);

        using var changed = await Send(_academic.Sf(_academic.F1), HttpMethod.Patch, uri, new ProgramPatch(Name: "Nou", CalendarMode: "modular", DurationYears: 4), tag);
        (await AcademicTestData.ReadAsync<ProgramDto>(changed)).Should().Match<ProgramDto>(p => p.Name == "Nou" && p.CalendarMode == "modular" && p.DurationYears == 4 && p.Code == program.Code);

        await CalendarApiCalls.ExpectProblemAsync(await Send(_academic.Sf(_academic.F1), HttpMethod.Patch, uri, new ProgramPatch(Name: "Vechi"), tag), HttpStatusCode.PreconditionFailed, "concurrency.precondition_failed", Ct);
        using var off = await Send(_academic.Sf(_academic.F1), HttpMethod.Patch, uri, new ProgramPatch(IsActive: false), "*");
        (await AcademicTestData.ReadAsync<ProgramDto>(off)).IsActive.Should().BeFalse();
        (await Send(_academic.Sf(_academic.F1), HttpMethod.Delete, uri)).StatusCode.Should().Be(HttpStatusCode.MethodNotAllowed);
    }

    [Fact]
    public async Task SRS_ACA_02_a_patch_to_an_unknown_time_grid_or_an_unknown_program_is_refused_and_the_row_is_untouched()
    {
        var (program, tag) = await _academic.CreateProgramAsync();
        var sf = _academic.Sf(_academic.F1);

        var problem = await CalendarApiCalls.ExpectProblemAsync(
            await Send(sf, HttpMethod.Patch, $"/api/v1/programs/{program.Id}", new ProgramPatch(TimeGridId: Guid.CreateVersion7()), tag),
            HttpStatusCode.UnprocessableEntity,
            "validation.failed",
            Ct);
        problem.Errors!.Keys.Should().Contain("timeGridId");
        await CalendarApiCalls.ExpectProblemAsync(
            await Send(sf, HttpMethod.Patch, $"/api/v1/programs/{Guid.CreateVersion7()}", new ProgramPatch(Name: "X"), "*"),
            HttpStatusCode.NotFound,
            "resource.not_found",
            Ct);

        _academic.AdvanceClock();
        (await _academic.Data.AsStudent().GetFromJsonAsync<ProgramDto[]>("/api/v1/programs", Ct))!.Should().Contain(p => p.Id == program.Id && p.TimeGridId == _academic.TimeGrid);
    }

    [Fact]
    public async Task SRS_ACA_02_everyone_reads_the_programs_filtered_by_faculty_cycle_and_language_and_the_list_is_conditional()
    {
        var (a, _) = await _academic.CreateProgramAsync(_academic.F1);
        using var master = await Send(
            _academic.Sf(_academic.F2),
            HttpMethod.Post,
            "/api/v1/programs",
            new ProgramCreate(_academic.F2, _academic.NextUpperCode(), "Management", "master", "en", "part_time", "standard", _academic.TimeGrid, 2));
        var b = await AcademicTestData.ReadAsync<ProgramDto>(master);
        var student = _academic.Data.AsStudent();

        (await student.GetFromJsonAsync<ProgramDto[]>($"/api/v1/programs?faculty={_academic.F1}", Ct))!.Should().Contain(p => p.Id == a.Id).And.NotContain(p => p.Id == b.Id);
        (await student.GetFromJsonAsync<ProgramDto[]>("/api/v1/programs?cycle=master&language=en", Ct))!.Select(p => p.Id).Should().Contain(b.Id).And.NotContain(a.Id);
        (await student.GetFromJsonAsync<ProgramDto[]>("/api/v1/programs?cycle=doctorate", Ct))!.Should().BeEmpty();

        using var all = await Send(student, HttpMethod.Get, "/api/v1/programs");
        using var again = await Send(student, HttpMethod.Get, "/api/v1/programs", ifNoneMatch: AcademicTestData.TagOf(all));
        again.StatusCode.Should().Be(HttpStatusCode.NotModified);
    }
}
