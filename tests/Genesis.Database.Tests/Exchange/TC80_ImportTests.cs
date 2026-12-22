using Genesis.Contracts.Exchange;
using Genesis.Database.Tests.Academic;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Exchange;

/// <summary>
/// TC-80, the exit test of the imports (SRS-DAT-07, D-49): two files with 200 data rows and 7 invalid ones in total. The preview of
/// each file lists exactly the invalid rows with their row and column and writes nothing; the commit applies the valid rows
/// atomically; importing the files again writes nothing. The fixtures use the faculty F1 and the programme TC80 of the test host.
/// </summary>
public sealed class TC80_ImportTests(PostgresFixture fixture) : IAsyncLifetime
{
    private const string ProgramCode = "TC80";

    private AcademicTestData _data = null!;

    public async ValueTask InitializeAsync()
    {
        _data = await AcademicTestData.CreateAsync(fixture, nameof(TC80_ImportTests));
        await _data.CreateProgramAsync(_data.F1, ProgramCode);
    }

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    private static byte[] Fixture(string name) => System.IO.File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Exchange", "Fixtures", name));

    private Task<HttpResponseMessage> UploadAsync(string kind, string fixtureName) =>
        ImportTestCalls.UploadAsync(_data.Sf(_data.F1), kind, fixtureName, Fixture(fixtureName), null, ("facultyId", _data.F1.ToString()));

    private async Task<ImportJobDto> UploadedAsync(string kind, string fixtureName) => await ImportTestCalls.JobAsync(await UploadAsync(kind, fixtureName));

    private async Task<ImportJobDto> CommittedAsync(ImportJobDto job) => await ImportTestCalls.JobAsync(await ImportTestCalls.CommitAsync(_data.Sf(_data.F1), job.Id));

    private static IEnumerable<(int Row, string? Column)> ErrorsOf(ImportJobDto job) =>
        job.Report!.Issues.Where(i => i.Severity == "error").OrderBy(i => i.Row).Select(i => (i.Row, i.Column));

    private Task<string> StateAsync(string table) => ImportTestCalls.FingerprintAsync(_data.Data, table);

    [Fact]
    public async Task TC80_the_preview_shows_exactly_the_seven_invalid_rows_with_row_and_column_and_writes_nothing()
    {
        var teachers = await StateAsync("teacher");
        var affiliations = await StateAsync("teacher_faculty_assignment");
        var courses = await StateAsync("course");
        var audit = await ImportTestCalls.CountAsync(_data.Data, "audit_event");

        var teacherJob = await UploadedAsync("teachers", "tc80-teachers.csv");
        var curriculaJob = await UploadedAsync("curricula", "tc80-curricula.csv");

        (teacherJob.Rows, teacherJob.Errors, teacherJob.Valid).Should().Be((100, 3, 97));
        (curriculaJob.Rows, curriculaJob.Errors, curriculaJob.Valid).Should().Be((100, 4, 96));
        (teacherJob.Rows + curriculaJob.Rows, teacherJob.Errors + curriculaJob.Errors).Should().Be((200, 7));
        ErrorsOf(teacherJob).Should().Equal([(18, "email"), (59, "email"), (92, "email")]);
        ErrorsOf(curriculaJob).Should().Equal([(13, "hours_lab"), (48, "hours_seminar"), (71, null), (86, null)]);
        curriculaJob.Report!.Issues.Where(i => i.Row is 71 or 86).Should().OnlyContain(i => i.Code == "exchange.import.duplicate_in_file");
        teacherJob.Report!.Issues.Concat(curriculaJob.Report.Issues).Should().OnlyContain(i => i.Severity == "error", because: "the files hold no warning");

        (await StateAsync("teacher")).Should().Be(teachers);
        (await StateAsync("teacher_faculty_assignment")).Should().Be(affiliations);
        (await StateAsync("course")).Should().Be(courses);
        (await ImportTestCalls.CountAsync(_data.Data, "audit_event")).Should().Be(audit);
    }

    [Fact]
    public async Task TC80_a_failure_on_the_last_valid_row_applies_nothing_and_the_normal_commit_applies_all_valid_rows()
    {
        var teacherJob = await UploadedAsync("teachers", "tc80-teachers.csv");
        var curriculaJob = await UploadedAsync("curricula", "tc80-curricula.csv");
        var courses = await StateAsync("course");
        var existingCourses = await ImportTestCalls.CountAsync(_data.Data, "course");
        var existingTeachers = await ImportTestCalls.CountAsync(_data.Data, "teacher");

        // A trap in the scratch clone that refuses the last valid course, created after the preview so the preview still passes.
        await ExecAsync("CREATE FUNCTION genesis.tc80_trap() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN IF NEW.code = 'C100' THEN RAISE EXCEPTION 'tc80 trap'; END IF; RETURN NEW; END $$");
        await ExecAsync("CREATE TRIGGER tc80_trap BEFORE INSERT ON genesis.course FOR EACH ROW EXECUTE FUNCTION genesis.tc80_trap()");

        var failed = await CommittedAsync(curriculaJob);
        failed.Status.Should().Be("failed");
        failed.Report!.Failure!.Code.Should().Be("exchange.import.failed");
        (await StateAsync("course")).Should().Be(courses, because: "the 95 courses before the refused one were rolled back with it");

        await ExecAsync("DROP TRIGGER tc80_trap ON genesis.course");
        await ExecAsync("DROP FUNCTION genesis.tc80_trap()");

        var teachersCommitted = await CommittedAsync(teacherJob);
        var curriculaCommitted = await CommittedAsync(await UploadedAsync("curricula", "tc80-curricula.csv"));
        teachersCommitted.Status.Should().Be("committed");
        curriculaCommitted.Status.Should().Be("committed");
        (teachersCommitted.Report!.Mapping.Created.Count + curriculaCommitted.Report!.Mapping.Created.Count).Should().Be(193);
        (await ImportTestCalls.CountAsync(_data.Data, "course")).Should().Be(existingCourses + 96);
        (await ImportTestCalls.CountAsync(_data.Data, "teacher")).Should().Be(existingTeachers + 97);
    }

    [Fact]
    public async Task TC80_a_second_run_of_both_files_writes_nothing()
    {
        (await CommittedAsync(await UploadedAsync("teachers", "tc80-teachers.csv"))).Status.Should().Be("committed");
        (await CommittedAsync(await UploadedAsync("curricula", "tc80-curricula.csv"))).Status.Should().Be("committed");
        var teachers = await StateAsync("teacher");
        var affiliations = await StateAsync("teacher_faculty_assignment");
        var courses = await StateAsync("course");
        var audit = await ImportTestCalls.CountAsync(_data.Data, "audit_event");

        var teacherAgain = await UploadedAsync("teachers", "tc80-teachers.csv");
        var curriculaAgain = await UploadedAsync("curricula", "tc80-curricula.csv");

        (teacherAgain.Unchanged, teacherAgain.Errors).Should().Be((97, 3));
        (curriculaAgain.Unchanged, curriculaAgain.Errors).Should().Be((96, 4));
        teacherAgain.Report!.Changes.Concat(curriculaAgain.Report!.Changes).Should().BeEmpty();
        (await CommittedAsync(teacherAgain)).Status.Should().Be("committed");
        (await CommittedAsync(curriculaAgain)).Status.Should().Be("committed");

        (await StateAsync("teacher")).Should().Be(teachers);
        (await StateAsync("teacher_faculty_assignment")).Should().Be(affiliations);
        (await StateAsync("course")).Should().Be(courses);
        (await ImportTestCalls.CountAsync(_data.Data, "audit_event")).Should().Be(audit);
    }

    private async Task ExecAsync(string sql)
    {
        await using var s = await Session.BeginAsync(_data.Data.Database, DatabaseRoles.Migrator);
        await s.ExecAsync(sql);
        await s.CommitAsync();
    }
}
