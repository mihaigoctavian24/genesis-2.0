using System.Net;
using Genesis.Contracts.Academic;
using Genesis.Contracts.Exchange;
using Genesis.Database.Tests.Academic;
using Genesis.Database.Tests.Identity.Infrastructure;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Exchange;

/// <summary>
/// SRS-EXC-01, SRS-EXC-02, SRS-DAT-06, SRS-DAT-07 and D-41 for the users kind: staff rows become invitations through the Identity
/// port under the same rules as <c>POST /users/invitations</c> and without an e-mail, student rows link to a group (pending when the
/// account does not exist yet), only the general secretariat and the administrator import users, and importing the same file again
/// writes nothing.
/// </summary>
public sealed class SRS_EXC_01_UserImportTests(PostgresFixture fixture) : IAsyncLifetime
{
    private const string Header = "email;full_name;role;faculty;program;group";

    private AcademicTestData _data = null!;
    private ProgramDto _program = null!;
    private GroupDto _group = null!;
    private string _facultyCode = null!;
    private int _counter;

    public async ValueTask InitializeAsync()
    {
        _data = await AcademicTestData.CreateAsync(fixture, nameof(SRS_EXC_01_UserImportTests));
        await ProvisioningSeed.InstitutionAsync(_data.Data.Database);
        (_program, _) = await _data.CreateProgramAsync(_data.F1);
        var (year, _) = await _data.CreateGroupAsync(_program.Id, "year", "Y1", size: 25);
        var (series, _) = await _data.CreateGroupAsync(_program.Id, "series", "S1", year.Id, size: 25);
        (_group, _) = await _data.CreateGroupAsync(_program.Id, "group", "G11", series.Id, size: 25);
        _facultyCode = (await ProvisioningSeed.ScalarAsync<string>(_data.Data.Database, "SELECT short_code FROM genesis.faculty WHERE id = $1", _data.F1))!;
    }

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Guid Semester => _data.Scenario.OpenSemester;

    private string Staff() => $"staff{Interlocked.Increment(ref _counter)}.{Guid.CreateVersion7().ToString("N")[^8..]}@ura.example";

    private string Student() => $"student{Interlocked.Increment(ref _counter)}.{Guid.CreateVersion7().ToString("N")[^8..]}@stud.ura.example";

    private static byte[] File(params string[] lines) => ImportTestCalls.Utf8(string.Join('\n', [Header, .. lines]) + "\n");

    private static string Line(string email, string role, string faculty = "", string program = "", string group = "") =>
        $"{email};Persoană de probă;{role};{faculty};{program};{group}";

    private Task<HttpResponseMessage> UploadAsync(HttpClient client, bool withSemester, params string[] lines) =>
        ImportTestCalls.UploadAsync(client, "users", "users.csv", File(lines), null, withSemester ? [("semesterId", Semester.ToString())] : []);

    private async Task<ImportJobDto> UploadedAsync(params string[] lines) =>
        await ImportTestCalls.JobAsync(await UploadAsync(_data.Data.AsSg(), true, lines));

    private async Task<ImportJobDto> UploadedAsAdminAsync(params string[] lines) =>
        await ImportTestCalls.JobAsync(await UploadAsync(_data.Data.AsAdmin(), true, lines));

    private async Task<ImportJobDto> CommittedAsync(ImportJobDto job) =>
        await ImportTestCalls.JobAsync(await ImportTestCalls.CommitAsync(_data.Data.AsSg(), job.Id));

    private async Task<ImportJobDto> CommittedAsAdminAsync(ImportJobDto job) =>
        await ImportTestCalls.JobAsync(await ImportTestCalls.CommitAsync(_data.Data.AsAdmin(), job.Id));

    private Task<long> CountAsync(string table) => ImportTestCalls.CountAsync(_data.Data, table);

    [Fact]
    public async Task SRS_EXC_01_staff_rows_become_invitations_without_an_email_and_nothing_is_written_before_the_commit()
    {
        var sf = Staff();
        var teacher = Staff();
        var dean = Staff();
        var invitations = await CountAsync("user_invitation");
        var outbox = await CountAsync("email_outbox");

        var job = await UploadedAsync(
            Line(sf, "faculty_secretariat", _facultyCode),
            Line(teacher, "teacher", _facultyCode, _program.Code),
            Line(dean.ToUpperInvariant(), "dean_office", _facultyCode));

        job.Status.Should().Be("validated");
        (job.Rows, job.Valid, job.Errors).Should().Be((3, 3, 0));
        job.Report!.Mapping.Created.Should().HaveCount(3).And.OnlyContain(r => r.EntityId != null);
        (await CountAsync("user_invitation")).Should().Be(invitations, because: "the preview applies the rows in a transaction that is rolled back");

        (await CommittedAsync(job)).Status.Should().Be("committed");
        (await CountAsync("user_invitation")).Should().Be(invitations + 3);
        (await ProvisioningSeed.ScalarAsync<long>(_data.Data.Database, "SELECT count(*) FROM genesis.user_invitation WHERE status = 'pending' AND invited_by = $1 AND email = ANY($2)", _data.Data.Actor, new[] { sf, teacher, dean }))
            .Should().Be(3);
        (await CountAsync("email_outbox")).Should().Be(outbox, because: "an import never sends an e-mail");
        (await ProvisioningSeed.ScalarAsync<long>(_data.Data.Database, "SELECT count(*) FROM genesis.audit_event WHERE entity = 'user_invitation' AND actor_id = $1", _data.Data.Actor))
            .Should().BeGreaterThanOrEqualTo(3);
    }

    [Fact]
    public async Task SRS_DAT_07_importing_the_same_users_again_gives_only_unchanged_rows_and_zero_writes()
    {
        var lines = new[] { Line(Staff(), "teacher", _facultyCode), Line(Staff(), "faculty_secretariat", _facultyCode), Line(Student(), "student", _facultyCode, _program.Code, _group.Code) };
        (await CommittedAsAdminAsync(await UploadedAsAdminAsync(lines))).Status.Should().Be("committed");

        var invitations = await ImportTestCalls.FingerprintAsync(_data.Data, "user_invitation");
        var pending = await ImportTestCalls.FingerprintAsync(_data.Data, "pending_student_membership");
        var audit = await CountAsync("audit_event");

        var again = await UploadedAsAdminAsync(lines);
        (again.Rows, again.Unchanged, again.Valid).Should().Be((3, 3, 3));
        again.Report!.Changes.Should().BeEmpty();
        (await CommittedAsAdminAsync(again)).Status.Should().Be("committed");

        (await ImportTestCalls.FingerprintAsync(_data.Data, "user_invitation")).Should().Be(invitations);
        (await ImportTestCalls.FingerprintAsync(_data.Data, "pending_student_membership")).Should().Be(pending);
        (await CountAsync("audit_event")).Should().Be(audit);
    }

    [Fact]
    public async Task SRS_EXC_01_a_staff_role_on_the_student_domain_is_refused_with_the_code_of_the_invitation_endpoint()
    {
        var job = await UploadedAsync(Line(Student(), "teacher", _facultyCode), Line(Staff(), "teacher", _facultyCode));

        job.Status.Should().Be("invalid");
        (job.Rows, job.Valid, job.Errors).Should().Be((2, 1, 1));
        var issue = job.Report!.Issues.Single(i => i.Severity == "error");
        (issue.Row, issue.Column, issue.Code).Should().Be((2, "email", "identity.invitation.domain_not_allowed"));
    }

    [Fact]
    public async Task SRS_EXC_01_the_assignability_table_decides_each_role_for_the_general_secretariat_and_the_administrator()
    {
        var lines = new[] { Line(Staff(), "admin"), Line(Staff(), "general_secretariat"), Line(Staff(), "teacher", _facultyCode) };

        var asSg = await UploadedAsync(lines);
        asSg.Report!.Issues.Where(i => i.Severity == "error").Select(i => (i.Row, i.Column, i.Code)).Should().Equal(
            (2, "role", "identity.user.role_not_assignable"),
            (3, "role", "identity.user.role_not_assignable"));
        (asSg.Valid, asSg.Errors).Should().Be((1, 2));

        var asAdmin = await ImportTestCalls.JobAsync(await UploadAsync(_data.Data.AsAdmin(), true, lines));
        (asAdmin.Valid, asAdmin.Errors).Should().Be((3, 0));
    }

    [Fact]
    public async Task SRS_EXC_01_a_role_that_needs_a_faculty_and_a_programme_without_a_faculty_name_the_column()
    {
        var job = await UploadedAsync(
            Line(Staff(), "faculty_secretariat"),
            Line(Staff(), "teacher", program: _program.Code),
            Line(Staff(), "teacher", "NOFACULTY"));

        job.Report!.Issues.Where(i => i.Severity == "error").Select(i => (i.Row, i.Column, i.Code)).Should().Equal(
            (2, "faculty", "validation.failed"),
            (3, "faculty", "validation.failed"),
            (4, "faculty", "exchange.import.reference_not_found"));
    }

    [Fact]
    public async Task SRS_EXC_01_an_address_with_other_roles_is_an_error_and_one_with_the_same_role_is_unchanged()
    {
        var holder = Staff();
        var id = await IdentitySeed.UserAsync(_data.Data.Database, email: holder);
        await IdentitySeed.RoleAsync(_data.Data.Database, id, "teacher", _data.F1);
        var invited = Staff();
        await ProvisioningSeed.InvitationAsync(_data.Data.Database, invited, $"[{{\"role\":\"teacher\",\"facultyId\":\"{_data.F1}\"}}]", _data.Data.Actor);

        var job = await UploadedAsync(
            Line(holder, "teacher", _facultyCode),
            Line(invited, "teacher", _facultyCode),
            Line(Staff(), "teacher", _facultyCode));
        (job.Unchanged, job.Errors, job.Valid).Should().Be((2, 0, 3));
        job.Report!.Mapping.Unchanged.Select(r => r.EntityId).Should().BeEquivalentTo([id, await ProvisioningSeed.ScalarAsync<Guid>(_data.Data.Database, "SELECT id FROM genesis.user_invitation WHERE email = $1", invited)]);

        var other = await UploadedAsync(Line(holder, "dean_office", _facultyCode), Line(invited, "faculty_secretariat", _facultyCode));
        other.Report!.Issues.Where(i => i.Severity == "error").Select(i => (i.Row, i.Column, i.Code)).Should().Equal(
            (2, "email", "exchange.import.account_conflict"),
            (3, "email", "exchange.import.account_conflict"));
    }

    [Fact]
    public async Task SRS_EXC_01_a_student_with_a_group_is_linked_at_once_with_an_account_and_pending_without_one()
    {
        var withAccount = Student();
        var id = await IdentitySeed.UserAsync(_data.Data.Database, email: withAccount);
        await IdentitySeed.RoleAsync(_data.Data.Database, id, "student");
        var withoutAccount = Student();
        var memberships = await CountAsync("student_membership");
        var pending = await CountAsync("pending_student_membership");

        var job = await UploadedAsAdminAsync(
            Line(withAccount, "student", _facultyCode, _program.Code, _group.Code),
            Line(withoutAccount, "student", _facultyCode, _program.Code, _group.Code),
            Line(Student(), "student"));

        (job.Rows, job.Valid, job.Errors, job.Unchanged).Should().Be((3, 3, 0, 1));
        (await CountAsync("student_membership")).Should().Be(memberships, because: "the preview writes nothing");

        (await CommittedAsAdminAsync(job)).Status.Should().Be("committed");
        (await CountAsync("student_membership")).Should().Be(memberships + 1);
        (await CountAsync("pending_student_membership")).Should().Be(pending + 1);
        (await ProvisioningSeed.ScalarAsync<long>(_data.Data.Database, "SELECT count(*) FROM genesis.pending_student_membership WHERE email = $1 AND student_group_id = $2", withoutAccount, _group.Id)).Should().Be(1);
    }

    [Fact]
    public async Task SRS_EXC_01_a_student_row_names_the_column_that_cannot_be_resolved()
    {
        var job = await UploadedAsAdminAsync(
            Line(Student(), "student", _facultyCode, _program.Code, "NOGROUP"),
            Line(Staff(), "student", _facultyCode, _program.Code, _group.Code),
            Line(Student(), "student", group: _group.Code));
        job.Report!.Issues.Where(i => i.Severity == "error").Select(i => (i.Row, i.Column, i.Code)).Should().Equal(
            (2, "group", "exchange.import.reference_not_found"),
            (3, "email", "identity.invitation.domain_not_allowed"),
            (4, "program", "validation.failed"));

        var withoutSemester = await ImportTestCalls.JobAsync(await UploadAsync(_data.Data.AsAdmin(), false, Line(Student(), "student", _facultyCode, _program.Code, _group.Code)));
        withoutSemester.Report!.Issues.Should().ContainSingle(i => i.Severity == "error" && i.Column == "group" && i.Code == "validation.failed");
    }

    [Fact]
    public async Task SRS_EXC_01_the_general_secretariat_reads_the_group_lists_and_so_cannot_link_students_through_the_import()
    {
        var job = await UploadedAsync(Line(Student(), "student", _facultyCode, _program.Code, _group.Code), Line(Student(), "student"));

        (job.Valid, job.Errors, job.Unchanged).Should().Be((1, 1, 1));
        var issue = job.Report!.Issues.Single(i => i.Severity == "error");
        (issue.Row, issue.Column, issue.Code).Should().Be((2, "group", "auth.forbidden"));
    }

    [Fact]
    public async Task SRS_EXC_02_only_the_general_secretariat_and_the_administrator_with_a_second_factor_import_users()
    {
        var csv = File(Line(Staff(), "teacher", _facultyCode));
        var invitations = await CountAsync("user_invitation");

        (await ImportTestCalls.UploadAsync(_data.Sf(_data.F1), "users", "users.csv", csv)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ImportTestCalls.UploadAsync(_data.Data.AsTeacher(), "users", "users.csv", csv)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ImportTestCalls.UploadAsync(_data.Data.Client("general_secretariat", "aal1"), "users", "users.csv", csv)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ImportTestCalls.UploadAsync(_data.Data.AsSg(), "users", "users.csv", csv)).StatusCode.Should().Be(HttpStatusCode.Accepted);
        (await ImportTestCalls.UploadAsync(_data.Data.AsAdmin(), "users", "users.csv", csv)).StatusCode.Should().Be(HttpStatusCode.Accepted);
        (await CountAsync("user_invitation")).Should().Be(invitations);
    }
}
