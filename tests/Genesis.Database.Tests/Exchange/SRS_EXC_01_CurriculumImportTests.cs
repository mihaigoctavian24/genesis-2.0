using System.Net;
using Genesis.Contracts.Academic;
using Genesis.Contracts.Exchange;
using Genesis.Database.Tests.Academic;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Exchange;

/// <summary>
/// SRS-EXC-01, SRS-EXC-02, SRS-DAT-06 and SRS-DAT-07 for the curricula and courses kinds: a row is a course of a programme of the
/// faculty of the upload and passes the validators of <c>POST /courses</c>; the programme must exist; importing the same file
/// again changes nothing.
/// </summary>
public sealed class SRS_EXC_01_CurriculumImportTests(PostgresFixture fixture) : IAsyncLifetime
{
    private const string Header = "program;course_code;name;name_en;study_year;semester;hours_lecture;hours_seminar;hours_lab;hours_project;ects;optional;department";

    private AcademicTestData _data = null!;
    private ProgramDto _program = null!;

    public async ValueTask InitializeAsync()
    {
        _data = await AcademicTestData.CreateAsync(fixture, nameof(SRS_EXC_01_CurriculumImportTests));
        (_program, _) = await _data.CreateProgramAsync(_data.F1);
    }

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string Line(string code, string name = "Disciplina", int year = 1, int semester = 1, string lecture = "2", string seminar = "1", string lab = "0", string project = "0", int ects = 5, string program = "", string optional = "", string department = "") =>
        $"{(program.Length > 0 ? program : _program.Code)};{code};{name};;{year};{semester};{lecture};{seminar};{lab};{project};{ects};{optional};{department}";

    private static byte[] File(params string[] lines) => ImportTestCalls.Utf8(string.Join('\n', [Header, .. lines]) + "\n");

    private async Task<HttpResponseMessage> UploadAsync(string kind, Guid faculty, params string[] lines) =>
        await ImportTestCalls.UploadAsync(_data.Sf(faculty), kind, kind + ".csv", File(lines), null, ("facultyId", faculty.ToString()));

    private async Task<ImportJobDto> UploadedAsync(string kind, params string[] lines) =>
        await ImportTestCalls.JobAsync(await UploadAsync(kind, _data.F1, lines));

    private async Task<ImportJobDto> CommittedAsync(ImportJobDto job) =>
        await ImportTestCalls.JobAsync(await ImportTestCalls.CommitAsync(_data.Sf(_data.F1), job.Id));

    private async Task<CourseDto> ReadAsync(Guid id)
    {
        using var response = await _data.Data.AsSg().GetAsync($"/api/v1/courses/{id}", Ct);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<CourseDto>(Ct))!;
    }

    [Fact]
    public async Task SRS_EXC_01_ten_courses_of_a_programme_are_created_with_their_hours_and_the_mapping()
    {
        var lines = Enumerable.Range(1, 10).Select(i => Line($"D{i:00}", name: $"Disciplina {i}", lab: "1", project: "2", optional: i == 3 ? "da" : "nu")).ToArray();

        var job = await UploadedAsync("curricula", lines);

        job.Status.Should().Be("validated");
        (job.Rows, job.Valid, job.Errors).Should().Be((10, 10, 0));
        job.Report!.Mapping.Created.Should().HaveCount(10);
        var committed = await CommittedAsync(job);
        committed.Status.Should().Be("committed");

        var created = committed.Report!.Mapping.Created;
        var third = await ReadAsync(created[2].EntityId!.Value);
        (third.Code, third.OwnerProgramId, third.IsOptional, third.Ects).Should().Be(("D03", _program.Id, true, 5));
        third.NominalWeeklyHours.Should().BeEquivalentTo(new Dictionary<string, int> { ["lecture"] = 2, ["seminar"] = 1, ["lab"] = 1, ["project"] = 2 });
    }

    [Fact]
    public async Task SRS_DAT_07_importing_the_same_file_again_gives_only_unchanged_rows_and_zero_writes()
    {
        var lines = Enumerable.Range(1, 10).Select(i => Line($"D{i:00}", lab: "1")).ToArray();
        (await CommittedAsync(await UploadedAsync("curricula", lines))).Status.Should().Be("committed");

        var courses = await ImportTestCalls.FingerprintAsync(_data.Data, "course");
        var audit = await ImportTestCalls.CountAsync(_data.Data, "audit_event");
        var again = await UploadedAsync("curricula", lines);

        (again.Rows, again.Unchanged, again.Valid).Should().Be((10, 10, 10));
        again.Report!.Changes.Should().BeEmpty();
        (await CommittedAsync(again)).Status.Should().Be("committed");
        (await ImportTestCalls.FingerprintAsync(_data.Data, "course")).Should().Be(courses);
        (await ImportTestCalls.CountAsync(_data.Data, "audit_event")).Should().Be(audit);
    }

    [Fact]
    public async Task SRS_DAT_07_a_preview_writes_nothing()
    {
        var courses = await ImportTestCalls.FingerprintAsync(_data.Data, "course");
        var audit = await ImportTestCalls.CountAsync(_data.Data, "audit_event");

        var job = await UploadedAsync("curricula", Line("D01"), Line("D02"));

        job.Report!.Mapping.Created.Should().HaveCount(2);
        (await ImportTestCalls.FingerprintAsync(_data.Data, "course")).Should().Be(courses);
        (await ImportTestCalls.CountAsync(_data.Data, "audit_event")).Should().Be(audit);
    }

    [Fact]
    public async Task SRS_EXC_02_a_changed_value_shows_its_old_and_new_text_and_the_commit_changes_the_course()
    {
        var (course, _) = await _data.CreateCourseAsync(_program.Id, "D01", name: "Nume vechi");

        var job = await UploadedAsync("curricula", Line("D01", name: "Nume nou", ects: 6, lab: "2"));

        var change = job.Report!.Changes.Single();
        change.Class.Should().Be("updated");
        change.Key.Should().Be($"{_program.Code}/D01");
        change.Columns.Should().BeEquivalentTo(
        [
            new ImportColumnChangeDto("name", "Nume vechi", "Nume nou"),
            new ImportColumnChangeDto("ects", "5", "6"),
            new ImportColumnChangeDto("hours_lab", "0", "2"),
        ]);
        (await CommittedAsync(job)).Status.Should().Be("committed");
        var changed = await ReadAsync(course.Id);
        (changed.Name, changed.Ects, changed.NominalWeeklyHours["lab"]).Should().Be(("Nume nou", 6, 2));
    }

    [Fact]
    public async Task SRS_EXC_02_hours_with_a_decimal_comma_are_an_error_naming_the_column_and_the_value()
    {
        var job = await UploadedAsync("curricula", Line("D01", lab: "2,5"), Line("D02"));

        var issue = job.Report!.Issues.Single(i => i.Severity == "error");
        (issue.Row, issue.Column, issue.Code, issue.Value).Should().Be((2, "hours_lab", "exchange.import.not_an_integer", "2,5"));
        (job.Valid, job.Errors).Should().Be((1, 1));
    }

    [Fact]
    public async Task SRS_EXC_02_an_unknown_programme_or_department_is_a_reference_error_naming_the_column()
    {
        var job = await UploadedAsync("curricula", Line("D01", program: "NUEXISTA"), Line("D02", department: "NUEXISTA"));

        job.Report!.Issues.Where(i => i.Severity == "error").Select(i => (i.Row, i.Column, i.Code)).Should().BeEquivalentTo(
        [
            (2, "program", "exchange.import.reference_not_found"),
            (3, "department", "exchange.import.reference_not_found"),
        ]);
    }

    [Fact]
    public async Task SRS_DAT_06_the_same_invalid_course_gets_the_same_code_through_the_api_and_the_import()
    {
        var api = await _data.Sf(_data.F1).PostAsJsonAsync(
            "/api/v1/courses",
            new CourseCreate(_program.Id, "D01", "Disciplina", 1, 1, 99, new Dictionary<string, decimal> { ["lecture"] = 2 }),
            Ct);
        var apiProblem = await CalendarApiCalls.ExpectProblemAsync(api, HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);

        var job = await UploadedAsync("curricula", Line("D01", ects: 99));

        var issue = job.Report!.Issues.Single();
        (issue.Code, issue.Column).Should().Be((apiProblem.Code, "ects"));
        apiProblem.Errors!.Keys.Should().Contain("ects");
    }

    [Fact]
    public async Task SRS_EXC_02_hours_above_the_limit_are_refused_by_the_validator_of_the_api()
    {
        var job = await UploadedAsync("curricula", Line("D01", lecture: "41"));

        var issue = job.Report!.Issues.Single();
        (issue.Row, issue.Code).Should().Be((2, "validation.failed"));
        issue.Message.Should().Contain("lecture");
    }

    [Fact]
    public async Task SRS_EXC_01_the_same_course_twice_in_a_file_is_an_error_on_the_second_row()
    {
        var job = await UploadedAsync("curricula", Line("D01"), Line("D01", name: "Din nou"), Line("D02"));

        var issue = job.Report!.Issues.Single(i => i.Severity == "error");
        (issue.Row, issue.Code).Should().Be((3, "exchange.import.duplicate_in_file"));
        (job.Valid, job.Errors).Should().Be((2, 1));
    }

    [Fact]
    public async Task SRS_EXC_01_a_courses_file_holds_one_discipline_and_a_second_one_is_an_error()
    {
        var (other, _) = await _data.CreateProgramAsync(_data.F1);

        var job = await UploadedAsync("courses", Line("D01"), Line("D01", program: other.Code), Line("D02"));

        job.Report!.Issues.Single(i => i.Severity == "error").Should().Match<ImportIssueDto>(i => i.Row == 4 && i.Column == "course_code" && i.Code == "validation.failed");
        job.Report.Mapping.Created.Should().HaveCount(2, because: "the discipline D01 of both programmes is one discipline");
        (await CommittedAsync(job)).Status.Should().Be("committed");
    }

    [Fact]
    public async Task SRS_EXC_01_the_courses_kind_is_idempotent_like_the_curricula_kind()
    {
        (await CommittedAsync(await UploadedAsync("courses", Line("D01")))).Status.Should().Be("committed");

        var again = await UploadedAsync("courses", Line("D01"));

        (again.Rows, again.Unchanged).Should().Be((1, 1));
    }

    [Theory]
    [InlineData("curricula")]
    [InlineData("courses")]
    public async Task SRS_EXC_01_a_secretariat_of_another_faculty_is_refused_and_nothing_is_stored(string kind)
    {
        var jobs = await ImportTestCalls.CountAsync(_data.Data, "exchange_job");

        using var forbidden = await ImportTestCalls.UploadAsync(_data.Sf(_data.F2), kind, kind + ".csv", File(Line("D01")), null, ("facultyId", _data.F1.ToString()));
        forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ImportTestCalls.CountAsync(_data.Data, "exchange_job")).Should().Be(jobs);
    }

    [Fact]
    public async Task SRS_EXC_01_a_programme_of_another_faculty_is_not_found_by_its_code()
    {
        var (foreign, _) = await _data.CreateProgramAsync(_data.F2);

        var job = await UploadedAsync("curricula", Line("D01", program: foreign.Code));

        job.Report!.Issues.Single().Should().Match<ImportIssueDto>(i => i.Column == "program" && i.Code == "exchange.import.reference_not_found");
    }
}
