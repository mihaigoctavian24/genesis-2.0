using System.Net;
using Genesis.Contracts.Academic;
using Genesis.Contracts.Exchange;
using Genesis.Database.Tests.Academic;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Exchange;

/// <summary>
/// SRS-EXC-01, SRS-EXC-02, SRS-DAT-06 and SRS-DAT-07 for the groups kind: the nodes of the tree arrive in any order and are applied
/// parent first, a node whose parent failed is an error, the validators are those of <c>POST /groups</c>, the academic year is the
/// one of the upload's semester, and importing the same file again changes nothing.
/// </summary>
public sealed class SRS_EXC_01_GroupImportTests(PostgresFixture fixture) : IAsyncLifetime
{
    private const string Header = "program;study_year;code;kind;parent_code;student_count";

    private AcademicTestData _data = null!;
    private ProgramDto _program = null!;

    public async ValueTask InitializeAsync()
    {
        _data = await AcademicTestData.CreateAsync(fixture, nameof(SRS_EXC_01_GroupImportTests));
        (_program, _) = await _data.CreateProgramAsync(_data.F1);
    }

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Guid Semester => _data.Scenario.OpenSemester;

    private string Line(string kind, string code, string? parent = null, int? size = null, int year = 1, string? program = null) =>
        $"{program ?? _program.Code};{year};{code};{kind};{parent};{size}";

    private static byte[] File(params string[] lines) => ImportTestCalls.Utf8(string.Join('\n', [Header, .. lines]) + "\n");

    private static Task<HttpResponseMessage> UploadAsync(HttpClient client, Guid faculty, Guid? semester, params string[] lines) =>
        ImportTestCalls.UploadAsync(
            client,
            "groups",
            "groups.csv",
            File(lines),
            null,
            semester is { } s ? [("facultyId", faculty.ToString()), ("semesterId", s.ToString())] : [("facultyId", faculty.ToString())]);

    private async Task<ImportJobDto> UploadedAsync(params string[] lines) =>
        await ImportTestCalls.JobAsync(await UploadAsync(_data.Sf(_data.F1), _data.F1, Semester, lines));

    private async Task<ImportJobDto> CommittedAsync(ImportJobDto job) =>
        await ImportTestCalls.JobAsync(await ImportTestCalls.CommitAsync(_data.Sf(_data.F1), job.Id));

    private string[] Tree() =>
    [
        Line("subgroup", "611a", "611", 14),
        Line("group", "611", "S1", 28),
        Line("subgroup", "611b", "611", 14),
        Line("series", "S1", "Y1", 55),
        Line("year", "Y1", size: 55),
    ];

    [Fact]
    public async Task SRS_EXC_01_a_tree_in_any_order_is_created_parent_first_and_the_mapping_keeps_the_rows_of_the_file()
    {
        var job = await UploadedAsync(Tree());

        job.Status.Should().Be("validated");
        (job.Rows, job.Valid, job.Errors).Should().Be((5, 5, 0));
        job.Report!.Mapping.Created.Select(m => m.Row).Should().Equal(2, 3, 4, 5, 6);
        var committed = await CommittedAsync(job);
        committed.Status.Should().Be("committed");

        var created = committed.Report!.Mapping.Created;
        await using var s = await Session.BeginAsync(_data.Data.Database, DatabaseRoles.Migrator);
        var year = (await s.RowsAsync("SELECT kind, code, program_id, parent_id FROM student_group WHERE id = $1", created[4].EntityId!.Value)).Single();
        (year[0], year[1], year[2], year[3]).Should().Be(("year", "Y1", _program.Id, null));
        var subgroup = (await s.RowsAsync("SELECT kind, size, study_year FROM student_group WHERE id = $1", created[0].EntityId!.Value)).Single();
        (subgroup[0], (int)subgroup[1]!, (short)subgroup[2]!).Should().Be(("subgroup", 14, (short)1));
    }

    [Fact]
    public async Task SRS_EXC_01_the_academic_year_of_the_nodes_is_the_one_of_the_semester_of_the_upload()
    {
        var created = (await CommittedAsync(await UploadedAsync(Line("year", "Y1", size: 40)))).Report!.Mapping.Created.Single().EntityId!.Value;

        await using var s = await Session.BeginAsync(_data.Data.Database, DatabaseRoles.Migrator);
        var nodeYear = await s.ScalarAsync<Guid>("SELECT academic_year_id FROM student_group WHERE id = $1", created);
        var semesterYear = await s.ScalarAsync<Guid>("SELECT academic_year_id FROM semester WHERE id = $1", Semester);
        nodeYear.Should().Be(semesterYear);
    }

    [Fact]
    public async Task SRS_DAT_07_importing_the_same_file_again_gives_only_unchanged_rows_and_zero_writes()
    {
        (await CommittedAsync(await UploadedAsync(Tree()))).Status.Should().Be("committed");
        var groups = await ImportTestCalls.FingerprintAsync(_data.Data, "student_group");
        var audit = await ImportTestCalls.CountAsync(_data.Data, "audit_event");

        var again = await UploadedAsync(Tree());

        (again.Rows, again.Unchanged, again.Valid).Should().Be((5, 5, 5));
        again.Report!.Changes.Should().BeEmpty();
        (await CommittedAsync(again)).Status.Should().Be("committed");
        (await ImportTestCalls.FingerprintAsync(_data.Data, "student_group")).Should().Be(groups);
        (await ImportTestCalls.CountAsync(_data.Data, "audit_event")).Should().Be(audit);
    }

    [Fact]
    public async Task SRS_DAT_07_a_preview_writes_nothing()
    {
        var groups = await ImportTestCalls.FingerprintAsync(_data.Data, "student_group");
        var audit = await ImportTestCalls.CountAsync(_data.Data, "audit_event");

        var job = await UploadedAsync(Tree());

        job.Report!.Mapping.Created.Should().HaveCount(5);
        (await ImportTestCalls.FingerprintAsync(_data.Data, "student_group")).Should().Be(groups);
        (await ImportTestCalls.CountAsync(_data.Data, "audit_event")).Should().Be(audit);
    }

    [Fact]
    public async Task SRS_EXC_01_a_node_whose_parent_row_has_an_error_depends_on_that_row()
    {
        var job = await UploadedAsync(
            Line("year", "Y1", size: 55, year: 9),
            Line("series", "S1", "Y1", 55, year: 9),
            Line("group", "611", "S1", 28, year: 9),
            Line("year", "Y2", size: 40, year: 2));

        job.Status.Should().Be("invalid");
        (job.Rows, job.Valid, job.Errors).Should().Be((4, 1, 3));
        var errors = job.Report!.Issues.Where(i => i.Severity == "error").OrderBy(i => i.Row).ToList();
        errors.Select(i => (i.Row, i.Code, i.Value)).Should().Equal(
            (2, "validation.failed", null),
            (3, "exchange.import.depends_on_row", "2"),
            (4, "exchange.import.depends_on_row", "3"));
    }

    [Fact]
    public async Task SRS_DAT_06_a_level_that_does_not_fit_under_its_parent_gets_the_code_of_the_api()
    {
        var job = await UploadedAsync(Line("year", "Y1", size: 55), Line("group", "611", "Y1", 28));

        var issue = job.Report!.Issues.Single();
        (issue.Row, issue.Column, issue.Code).Should().Be((3, "kind", "academic.group.invalid_level"));
        job.Valid.Should().Be(1);
    }

    [Fact]
    public async Task SRS_EXC_01_a_parent_that_is_nowhere_is_a_reference_error_and_a_leaf_without_a_count_is_a_size_error()
    {
        var job = await UploadedAsync(Line("series", "S1", "LIPSA", 55), Line("year", "Y1"));

        job.Report!.Issues.Where(i => i.Severity == "error").Select(i => (i.Row, i.Column, i.Code)).Should().BeEquivalentTo(
        [
            (2, "parent_code", "exchange.import.reference_not_found"),
            (3, "student_count", "academic.group.size_required"),
        ]);
    }

    [Fact]
    public async Task SRS_EXC_01_a_parent_already_in_the_registry_is_found_without_being_in_the_file()
    {
        (await CommittedAsync(await UploadedAsync(Line("year", "Y1", size: 55)))).Status.Should().Be("committed");

        var job = await UploadedAsync(Line("series", "S1", "Y1", 55));

        job.Report!.Mapping.Created.Should().HaveCount(1);
    }

    [Fact]
    public async Task SRS_EXC_02_a_new_student_count_changes_the_node_and_a_node_in_another_place_is_an_error()
    {
        (await CommittedAsync(await UploadedAsync(Tree()))).Status.Should().Be("committed");

        var job = await UploadedAsync(
            Line("subgroup", "611a", "611", 15),
            Line("series", "611b", "611", 14),
            Line("group", "611", "S1", 28));

        job.Report!.Changes.Single().Columns.Should().BeEquivalentTo([new ImportColumnChangeDto("student_count", "14", "15")]);
        var issue = job.Report.Issues.Single(i => i.Severity == "error");
        (issue.Row, issue.Column, issue.Code).Should().Be((3, "kind", "academic.group.invalid_level"));
        (job.Report.Mapping.Updated.Count, job.Report.Mapping.Unchanged.Count).Should().Be((1, 1));
    }

    [Fact]
    public async Task SRS_EXC_01_a_programme_of_the_faculty_is_required()
    {
        var job = await UploadedAsync(Line("year", "Y1", size: 55, program: "NUEXISTA"));

        job.Report!.Issues.Single().Should().Match<ImportIssueDto>(i => i.Column == "program" && i.Code == "exchange.import.reference_not_found");
    }

    [Fact]
    public async Task SRS_EXC_01_the_semester_is_required_and_must_exist()
    {
        using var without = await UploadAsync(_data.Sf(_data.F1), _data.F1, null, Line("year", "Y1", size: 55));
        without.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);

        using var unknown = await UploadAsync(_data.Sf(_data.F1), _data.F1, Guid.NewGuid(), Line("year", "Y1", size: 55));
        unknown.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task SRS_EXC_01_a_secretariat_of_another_faculty_is_refused_and_nothing_is_stored()
    {
        var jobs = await ImportTestCalls.CountAsync(_data.Data, "exchange_job");

        using var response = await UploadAsync(_data.Sf(_data.F2), _data.F1, Semester, Line("year", "Y1", size: 55));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ImportTestCalls.CountAsync(_data.Data, "exchange_job")).Should().Be(jobs);
    }
}
