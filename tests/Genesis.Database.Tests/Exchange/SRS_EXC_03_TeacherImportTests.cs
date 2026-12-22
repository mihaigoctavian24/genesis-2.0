using System.Net;
using Genesis.Contracts.Availability;
using Genesis.Contracts.Exchange;
using Genesis.Database.Tests.Availability;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Exchange;

/// <summary>
/// SRS-EXC-03, SRS-EXC-01 and SRS-DAT-07 for the teachers kind: a teacher is one record for the university, found by e-mail address
/// without regard to case, so an address of another faculty becomes an affiliation, the same address twice in a file is an error,
/// and importing the same file again writes nothing.
/// </summary>
public sealed class SRS_EXC_03_TeacherImportTests(PostgresFixture fixture) : IAsyncLifetime
{
    private const string Header = "full_name;academic_title;email;primary_faculty;department;employment;affiliation";

    private AvailabilityTestData _data = null!;
    private string _codeOfF1 = null!;
    private string _codeOfF2 = null!;

    public async ValueTask InitializeAsync()
    {
        _data = await AvailabilityTestData.CreateAsync(fixture, nameof(SRS_EXC_03_TeacherImportTests));
        _codeOfF1 = await CodeOfAsync(_data.F1);
        _codeOfF2 = await CodeOfAsync(_data.F2);
    }

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<string> CodeOfAsync(Guid faculty)
    {
        await using var s = await Session.BeginAsync(_data.Academic.Data.Database, DatabaseRoles.Migrator);
        return await s.ScalarAsync<string>("SELECT short_code FROM faculty WHERE id = $1", faculty);
    }

    private static byte[] File(params string[] lines) => ImportTestCalls.Utf8(string.Join('\n', [Header, .. lines]) + "\n");

    private string Line(string email, string name = "Ion Popescu", string employment = "tenured", string? faculty = null, string title = "Conf. dr.", string department = "", string affiliation = "") =>
        $"{name};{title};{email};{faculty ?? _codeOfF1};{department};{employment};{affiliation}";

    private Task<HttpResponseMessage> UploadAsync(Guid faculty, params string[] lines) =>
        ImportTestCalls.UploadAsync(_data.Sf(faculty), "teachers", "teachers.csv", File(lines), null, ("facultyId", faculty.ToString()));

    private async Task<ImportJobDto> UploadedAsync(Guid faculty, params string[] lines) =>
        await ImportTestCalls.JobAsync(await UploadAsync(faculty, lines));

    private async Task<TeacherDto> ReadAsync(Guid id)
    {
        using var response = await _data.Sg().GetAsync($"/api/v1/teachers/{id}", Ct);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<TeacherDto>(Ct))!;
    }

    [Fact]
    public async Task SRS_EXC_03_new_teachers_are_created_with_the_faculty_of_the_import_as_primary_and_affiliation()
    {
        var emails = Enumerable.Range(0, 5).Select(_ => _data.NextEmail()).ToArray();
        var job = await UploadedAsync(_data.F1, [.. emails.Select(e => Line(e))]);

        job.Status.Should().Be("validated");
        (job.Rows, job.Valid, job.Errors, job.Unchanged).Should().Be((5, 5, 0, 0));
        job.Report!.Mapping.Created.Should().HaveCount(5);

        var committed = await ImportTestCalls.JobAsync(await ImportTestCalls.CommitAsync(_data.Sf(_data.F1), job.Id));
        committed.Status.Should().Be("committed");
        var teacher = await ReadAsync(committed.Report!.Mapping.Created[0].EntityId!.Value);
        teacher.PrimaryFacultyId.Should().Be(_data.F1);
        teacher.Affiliations.Should().ContainSingle(a => a.FacultyId == _data.F1 && a.Role == "tenured");
    }

    [Fact]
    public async Task SRS_DAT_07_importing_the_same_file_again_gives_only_unchanged_rows_and_zero_writes()
    {
        var lines = Enumerable.Range(0, 5).Select(_ => Line(_data.NextEmail(), employment: "associate")).ToArray();
        var first = await UploadedAsync(_data.F1, lines);
        (await ImportTestCalls.JobAsync(await ImportTestCalls.CommitAsync(_data.Sf(_data.F1), first.Id))).Status.Should().Be("committed");

        var before = await ImportTestCalls.FingerprintAsync(_data.Academic.Data, "teacher");
        var affiliations = await ImportTestCalls.FingerprintAsync(_data.Academic.Data, "teacher_faculty_assignment");
        var audit = await ImportTestCalls.CountAsync(_data.Academic.Data, "audit_event");

        var again = await UploadedAsync(_data.F1, lines);
        (again.Rows, again.Unchanged, again.Valid).Should().Be((5, 5, 5));
        again.Report!.Changes.Should().BeEmpty();
        (await ImportTestCalls.JobAsync(await ImportTestCalls.CommitAsync(_data.Sf(_data.F1), again.Id))).Status.Should().Be("committed");

        (await ImportTestCalls.FingerprintAsync(_data.Academic.Data, "teacher")).Should().Be(before);
        (await ImportTestCalls.FingerprintAsync(_data.Academic.Data, "teacher_faculty_assignment")).Should().Be(affiliations);
        (await ImportTestCalls.CountAsync(_data.Academic.Data, "audit_event")).Should().Be(audit);
    }

    [Fact]
    public async Task SRS_EXC_03_a_teacher_of_another_faculty_becomes_an_affiliation_and_not_a_second_teacher()
    {
        var (other, _) = await _data.CreateTeacherAsync(_data.F2, name: "Profesor din F2");

        var job = await UploadedAsync(_data.F1, Line(other.Email!.ToUpperInvariant(), name: "Alt nume", employment: "associate"));

        job.Report!.Mapping.Updated.Should().ContainSingle().Which.EntityId.Should().Be(other.Id);
        var change = job.Report.Changes.Single();
        change.Class.Should().Be("updated");
        change.Columns.Should().BeEquivalentTo([new ImportColumnChangeDto("affiliation", null, "+" + _codeOfF1)]);

        (await ImportTestCalls.JobAsync(await ImportTestCalls.CommitAsync(_data.Sf(_data.F1), job.Id))).Status.Should().Be("committed");
        (await _data.CountTeachersAsync(other.Email!)).Should().Be(1);
        var teacher = await ReadAsync(other.Id);
        teacher.FullName.Should().Be("Profesor din F2", because: "the data of a teacher of another faculty is not changed by the import");
        teacher.PrimaryFacultyId.Should().Be(_data.F2);
        teacher.Affiliations.Select(a => a.FacultyId).Should().BeEquivalentTo([_data.F1, _data.F2]);

        var again = await UploadedAsync(_data.F1, Line(other.Email!, name: "Alt nume", employment: "associate"));
        (again.Unchanged, again.Report!.Changes.Count).Should().Be((1, 0));
    }

    [Fact]
    public async Task SRS_EXC_03_the_same_address_twice_in_a_file_is_an_error_on_the_second_row_whatever_its_case()
    {
        var email = _data.NextEmail();

        var job = await UploadedAsync(_data.F1, Line(email), Line(email.ToUpperInvariant(), name: "Duplicat"), Line(_data.NextEmail()));

        job.Status.Should().Be("invalid");
        (job.Rows, job.Valid, job.Errors).Should().Be((3, 2, 1));
        var issue = job.Report!.Issues.Single(i => i.Severity == "error");
        (issue.Row, issue.Code, issue.Value).Should().Be((3, "exchange.import.duplicate_in_file", "2"));
    }

    [Fact]
    public async Task SRS_EXC_03_an_address_that_is_not_valid_is_an_error_naming_the_email_column()
    {
        var job = await UploadedAsync(_data.F1, Line("nu-este-o-adresa"), Line(_data.NextEmail()));

        var issue = job.Report!.Issues.Single(i => i.Severity == "error");
        (issue.Row, issue.Column).Should().Be((2, "email"));
        (job.Valid, job.Errors).Should().Be((1, 1));
    }

    [Fact]
    public async Task SRS_EXC_03_unknown_references_and_a_faculty_the_file_is_not_for_are_row_errors()
    {
        var job = await UploadedAsync(
            _data.F1,
            Line(_data.NextEmail(), faculty: "NUEXISTA"),
            Line(_data.NextEmail(), department: "NUEXISTA"),
            Line(_data.NextEmail(), faculty: _codeOfF2),
            Line(_data.NextEmail(), employment: "visitor"));

        job.Report!.Issues.Where(i => i.Severity == "error").Select(i => (i.Row, i.Column, i.Code)).Should().BeEquivalentTo(
        [
            (2, "primary_faculty", "exchange.import.reference_not_found"),
            (3, "department", "exchange.import.reference_not_found"),
            (4, "primary_faculty", "validation.failed"),
            (5, "employment", "validation.failed"),
        ]);
    }

    [Fact]
    public async Task SRS_EXC_03_a_teacher_of_the_faculty_gets_the_changed_name_and_employment_and_keeps_an_empty_title()
    {
        var (teacher, _) = await _data.CreateTeacherAsync(_data.F1, name: "Nume vechi", employment: "tenured");

        var job = await UploadedAsync(_data.F1, Line(teacher.Email!, name: "Nume nou", employment: "associate", title: string.Empty));

        job.Report!.Changes.Single().Columns.Should().BeEquivalentTo(
        [
            new ImportColumnChangeDto("full_name", "Nume vechi", "Nume nou"),
            new ImportColumnChangeDto("employment", "tenured", "associate"),
        ]);
        (await ImportTestCalls.JobAsync(await ImportTestCalls.CommitAsync(_data.Sf(_data.F1), job.Id))).Status.Should().Be("committed");
        var changed = await ReadAsync(teacher.Id);
        (changed.FullName, changed.Employment, changed.AcademicTitle).Should().Be(("Nume nou", "associate", "Conf. dr."));
    }

    [Fact]
    public async Task SRS_DAT_07_a_preview_writes_nothing()
    {
        var teachers = await ImportTestCalls.FingerprintAsync(_data.Academic.Data, "teacher");
        var audit = await ImportTestCalls.CountAsync(_data.Academic.Data, "audit_event");

        var job = await UploadedAsync(_data.F1, Line(_data.NextEmail()), Line(_data.NextEmail()));

        job.Report!.Mapping.Created.Should().HaveCount(2);
        (await ImportTestCalls.FingerprintAsync(_data.Academic.Data, "teacher")).Should().Be(teachers);
        (await ImportTestCalls.CountAsync(_data.Academic.Data, "audit_event")).Should().Be(audit);
    }

    [Fact]
    public async Task SRS_EXC_03_a_secretariat_of_another_faculty_importing_for_this_one_is_refused_and_nothing_is_stored()
    {
        var jobs = await ImportTestCalls.CountAsync(_data.Academic.Data, "exchange_job");

        using var response = await ImportTestCalls.UploadAsync(
            _data.Sf(_data.F2), "teachers", "teachers.csv", File(Line(_data.NextEmail())), null, ("facultyId", _data.F1.ToString()));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ImportTestCalls.CountAsync(_data.Academic.Data, "exchange_job")).Should().Be(jobs);
    }

    [Fact]
    public async Task SRS_EXC_03_the_faculty_is_required_and_the_general_secretariat_has_no_teachers_import()
    {
        using var withoutFaculty = await ImportTestCalls.UploadAsync(_data.Sf(_data.F1), "teachers", "teachers.csv", File(Line(_data.NextEmail())));
        withoutFaculty.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);

        using var asSg = await ImportTestCalls.UploadAsync(_data.Sg(), "teachers", "teachers.csv", File(Line(_data.NextEmail())), null, ("facultyId", _data.F1.ToString()));
        asSg.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
