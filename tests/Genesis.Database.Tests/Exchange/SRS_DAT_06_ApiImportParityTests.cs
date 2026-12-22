using System.Net;
using System.Text.Json;
using Genesis.Contracts.Academic;
using Genesis.Contracts.Availability;
using Genesis.Contracts.Errors;
using Genesis.Contracts.Identity;
using Genesis.Contracts.Spaces;
using Genesis.Database.Tests.Academic;
using Genesis.Database.Tests.Identity.Infrastructure;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Exchange;

/// <summary>
/// SRS-DAT-06 and D-39: an import row passes the validators of the API call that makes the same change, so the same invalid input
/// gets the same error code whether it arrives as a request or as a row of a file. Each case sends the invalid input through the API
/// endpoint and through the import of its kind and expects the one code from both.
/// </summary>
public sealed class SRS_DAT_06_ApiImportParityTests(PostgresFixture fixture) : IAsyncLifetime
{
    private AcademicTestData _data = null!;
    private ProgramDto _program = null!;
    private GroupDto _year = null!;
    private BuildingDto _building = null!;
    private string _facultyCode = null!;
    private Dictionary<string, Case> _cases = null!;

    public async ValueTask InitializeAsync()
    {
        _data = await AcademicTestData.CreateAsync(fixture, nameof(SRS_DAT_06_ApiImportParityTests));
        await ProvisioningSeed.InstitutionAsync(_data.Data.Database);
        _building = await _data.Data.CreateBuildingAsync("BX");
        (_program, _) = await _data.CreateProgramAsync(_data.F1);
        (_year, _) = await _data.CreateGroupAsync(_program.Id, "year", "PY", size: 40);
        _facultyCode = (await ProvisioningSeed.ScalarAsync<string>(_data.Data.Database, "SELECT short_code FROM genesis.faculty WHERE id = $1", _data.F1))!;
        _cases = BuildCases();
    }

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record Case(Func<Task<string>> Api, Func<Task<string>> Import, string Expected);

    private static readonly string[] Names =
    [
        "rooms_capacity_missing",
        "rooms_unknown_feature",
        "rooms_capacity_on_virtual",
        "teachers_bad_email",
        "teachers_unknown_employment",
        "curricula_ects_out_of_range",
        "curricula_negative_hours",
        "groups_level_under_the_wrong_parent",
        "groups_leaf_without_size",
        "users_staff_role_on_the_student_domain",
        "users_role_the_caller_may_not_assign",
        "users_faculty_secretariat_without_a_faculty",
    ];

    public static TheoryData<string> CaseNames => [.. Names];

    [Theory]
    [MemberData(nameof(CaseNames))]
    public async Task SRS_DAT_06_the_api_and_the_import_answer_the_same_code(string name)
    {
        var parity = _cases[name];

        var api = await parity.Api();
        var import = await parity.Import();

        api.Should().Be(parity.Expected, because: "the API refuses " + name);
        import.Should().Be(api, because: "the import of " + name + " passes the validators of the API");
    }

    [Fact]
    public void SRS_DAT_06_the_cases_cover_five_kinds()
    {
        Names.Length.Should().BeGreaterThanOrEqualTo(10);
        Names.Select(n => n.Split('_')[0]).Distinct().Should().HaveCountGreaterThanOrEqualTo(5);
        _cases.Keys.Should().BeEquivalentTo(Names);
    }

    private Dictionary<string, Case> BuildCases() => new(StringComparer.Ordinal)
    {
        ["rooms_capacity_missing"] = new(
            () => RoomApiAsync(new RoomCreate(_building.Id, "A", "seminar", 1)),
            () => ImportAsync("rooms", _data.Data.AsSg(), "building_code;number;name;floor;capacity;room_type;features;priority_faculty;booking_policy", "BX;A;;1;;seminar;;;"),
            "validation.failed"),
        ["rooms_unknown_feature"] = new(
            () => RoomApiAsync(new RoomCreate(_building.Id, "B", "seminar", 1, 20, Features: JsonSerializer.SerializeToElement(new { projektor = true }))),
            () => ImportAsync("rooms", _data.Data.AsSg(), "building_code;number;name;floor;capacity;room_type;features;priority_faculty;booking_policy", "BX;B;;1;20;seminar;projektor=true;;"),
            "spaces.room.unknown_feature"),
        ["rooms_capacity_on_virtual"] = new(
            () => RoomApiAsync(new RoomCreate(_building.Id, "C", "virtual", 1, 20)),
            () => ImportAsync("rooms", _data.Data.AsSg(), "building_code;number;name;floor;capacity;room_type;features;priority_faculty;booking_policy", "BX;C;;1;20;virtual;;;"),
            "validation.failed"),
        ["teachers_bad_email"] = new(
            () => TeacherApiAsync(new TeacherCreate("nu-este-o-adresa", "Ion Popescu", "tenured", "Conf. dr.")),
            () => ImportAsync("teachers", _data.Sf(_data.F1), TeacherHeader, $"Ion Popescu;Conf. dr.;nu-este-o-adresa;{_facultyCode};;tenured;", facultyId: _data.F1),
            "validation.failed"),
        ["teachers_unknown_employment"] = new(
            () => TeacherApiAsync(new TeacherCreate("ion.popescu@ura.example", "Ion Popescu", "visitor", "Conf. dr.")),
            () => ImportAsync("teachers", _data.Sf(_data.F1), TeacherHeader, $"Ion Popescu;Conf. dr.;ion.popescu@ura.example;{_facultyCode};;visitor;", facultyId: _data.F1),
            "validation.failed"),
        ["curricula_ects_out_of_range"] = new(
            () => CourseApiAsync(new CourseCreate(_program.Id, "P01", "Disciplina", 1, 1, 31, new Dictionary<string, decimal> { ["lecture"] = 2 })),
            () => ImportAsync("curricula", _data.Sf(_data.F1), CourseHeader, $"{_program.Code};P01;Disciplina;;1;1;2;1;0;0;31;nu;", facultyId: _data.F1),
            "validation.failed"),
        ["curricula_negative_hours"] = new(
            () => CourseApiAsync(new CourseCreate(_program.Id, "P02", "Disciplina", 1, 1, 5, new Dictionary<string, decimal> { ["lecture"] = -1 })),
            () => ImportAsync("curricula", _data.Sf(_data.F1), CourseHeader, $"{_program.Code};P02;Disciplina;;1;1;-1;1;0;0;5;nu;", facultyId: _data.F1),
            "validation.failed"),
        ["groups_level_under_the_wrong_parent"] = new(
            () => GroupApiAsync(new GroupCreate("group", "PX1", ParentId: _year.Id, Size: 10)),
            () => ImportAsync("groups", _data.Sf(_data.F1), GroupHeader, $"{_program.Code};1;PX1;group;PY;10", facultyId: _data.F1, semesterId: _data.Scenario.OpenSemester),
            "academic.group.invalid_level"),
        ["groups_leaf_without_size"] = new(
            () => GroupApiAsync(new GroupCreate("year", "PX2", ProgramId: _program.Id, AcademicYearId: _data.AcademicYear, StudyYear: 1)),
            () => ImportAsync("groups", _data.Sf(_data.F1), GroupHeader, $"{_program.Code};1;PX2;year;;", facultyId: _data.F1, semesterId: _data.Scenario.OpenSemester),
            "academic.group.size_required"),
        ["users_staff_role_on_the_student_domain"] = new(
            () => InvitationApiAsync(new InvitationRow("student.parity@stud.ura.example", "teacher", _data.F1)),
            () => ImportAsync("users", _data.Data.AsSg(), UserHeader, $"student.parity@stud.ura.example;Persoană;teacher;{_facultyCode};;"),
            "identity.invitation.domain_not_allowed"),
        ["users_role_the_caller_may_not_assign"] = new(
            () => InvitationApiAsync(new InvitationRow("admin.parity@ura.example", "admin")),
            () => ImportAsync("users", _data.Data.AsSg(), UserHeader, "admin.parity@ura.example;Persoană;admin;;;"),
            "identity.user.role_not_assignable"),
        ["users_faculty_secretariat_without_a_faculty"] = new(
            () => InvitationApiAsync(new InvitationRow("sf.parity@ura.example", "faculty_secretariat")),
            () => ImportAsync("users", _data.Data.AsSg(), UserHeader, "sf.parity@ura.example;Persoană;faculty_secretariat;;;"),
            "validation.failed"),
    };

    private const string TeacherHeader = "full_name;academic_title;email;primary_faculty;department;employment;affiliation";
    private const string CourseHeader = "program;course_code;name;name_en;study_year;semester;hours_lecture;hours_seminar;hours_lab;hours_project;ects;optional;department";
    private const string GroupHeader = "program;study_year;code;kind;parent_code;student_count";
    private const string UserHeader = "email;full_name;role;faculty;program;group";

    private async Task<string> RoomApiAsync(RoomCreate body) => await ProblemCodeAsync(await _data.Data.AsSg().PostAsJsonAsync("/api/v1/rooms", body, Ct));

    private async Task<string> TeacherApiAsync(TeacherCreate body) => await ProblemCodeAsync(await _data.Sf(_data.F1).PostAsJsonAsync("/api/v1/teachers", body, Ct));

    private async Task<string> CourseApiAsync(CourseCreate body) => await ProblemCodeAsync(await _data.Sf(_data.F1).PostAsJsonAsync("/api/v1/courses", body, Ct));

    private async Task<string> GroupApiAsync(GroupCreate body) => await ProblemCodeAsync(await _data.Sf(_data.F1).PostAsJsonAsync("/api/v1/groups", body, Ct));

    private async Task<string> InvitationApiAsync(InvitationRow row)
    {
        using var response = await _data.Data.AsSg().PostAsJsonAsync("/api/v1/users/invitations", new InvitationRequest([row]), Ct);
        response.StatusCode.Should().Be(HttpStatusCode.Accepted, because: await response.Content.ReadAsStringAsync(Ct));
        var result = (await response.Content.ReadFromJsonAsync<InvitationResultDto>(Ct))!;
        return result.Rows.Single().Code ?? "(accepted)";
    }

    private static async Task<string> ProblemCodeAsync(HttpResponseMessage response)
    {
        using (response)
        {
            response.StatusCode.Should().BeOneOf([HttpStatusCode.UnprocessableEntity, HttpStatusCode.Conflict], because: await response.Content.ReadAsStringAsync(Ct));
            return (await response.Content.ReadFromJsonAsync<GenesisProblem>(Ct))!.Code;
        }
    }

    private static async Task<string> ImportAsync(string kind, HttpClient client, string header, string line, Guid? facultyId = null, Guid? semesterId = null)
    {
        var fields = new List<(string, string)>();
        if (facultyId is { } faculty)
        {
            fields.Add(("facultyId", faculty.ToString()));
        }

        if (semesterId is { } semester)
        {
            fields.Add(("semesterId", semester.ToString()));
        }

        var content = ImportTestCalls.Utf8(header + "\n" + line + "\n");
        var job = await ImportTestCalls.JobAsync(await ImportTestCalls.UploadAsync(client, kind, kind + ".csv", content, null, [.. fields]));
        return job.Report!.Issues.Single(i => i.Severity == "error").Code;
    }
}
