using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Contracts.Errors;
using Genesis.Contracts.Identity;
using Genesis.Database.Tests.Identity.Infrastructure;
using Genesis.Database.Tests.Infrastructure;
using Genesis.TestSupport;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Genesis.Database.Tests.Identity;

/// <summary>
/// SRS-IAM-03, SRS-IAM-06 and D-11, D-12, D-17: students are attached to groups by e-mail before or after their first
/// sign-in, only within the group's faculty, and a link or unlink is seen on the student's next request.
/// </summary>
public sealed class SRS_IAM_03_GroupStudentTests(PostgresFixture postgres, RedisFixture redis) : IAsyncLifetime
{
    private TestDatabase _database = null!;
    private Scenario _scenario = null!;
    private IdentityApiFactory _factory = null!;
    private Guid _groupOfF2;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _database = await postgres.CloneAsync(nameof(SRS_IAM_03_GroupStudentTests));
        _scenario = await ScenarioBuilder.BuildAsync(_database);
        await ProvisioningSeed.InstitutionAsync(_database);
        _factory = new IdentityApiFactory(_database, redis.ConnectionString);

        var program = Guid.CreateVersion7();
        _groupOfF2 = Guid.CreateVersion7();
        await IdentitySeed.ExecAsync(
            _database,
            "INSERT INTO genesis.program (id, faculty_id, code, name, cycle, language, study_form, calendar_mode, time_grid_id, duration_years) " +
            "SELECT $1, $2, 'P2', 'Program Two', 'bachelor', 'ro', 'full_time', 'standard', (SELECT id FROM genesis.time_grid ORDER BY name LIMIT 1), 3",
            program,
            _scenario.F2);
        await IdentitySeed.ExecAsync(
            _database,
            "INSERT INTO genesis.student_group (id, program_id, academic_year_id, parent_id, kind, study_year, code, label) " +
            "SELECT $1, $2, academic_year_id, NULL, 'year', 1, 'Y2', 'Year 2' FROM genesis.student_group WHERE id = $3",
            _groupOfF2,
            program,
            _scenario.YearGroup);
    }

    public async ValueTask DisposeAsync()
    {
        _factory.Dispose();
        await _database.DisposeAsync();
    }

    private Guid Group => _scenario.LeafGroup;

    private async Task<(Guid Id, string Email, HttpClient Client)> ActorAsync(string role, Guid? faculty = null, string aal = "aal2")
    {
        var id = Guid.CreateVersion7();
        var email = $"{id:N}@ura.example";
        await IdentitySeed.UserAsync(_database, email: email, id: id);
        await IdentitySeed.RoleAsync(_database, id, role, faculty);
        return (id, email, _factory.CreateClientFor(id, email, aal));
    }

    private async Task<(Guid Id, string Email, HttpClient Client)> StudentAsync(string? email = null)
    {
        var id = Guid.CreateVersion7();
        email ??= $"s{id:N}@{ProvisioningSeed.StudentDomain}";
        await IdentitySeed.UserAsync(_database, email: email, id: id);
        await IdentitySeed.RoleAsync(_database, id, AppRoles.Student);
        return (id, email, _factory.CreateClientFor(id, email));
    }

    private static StringContent Body(string email) => new($$"""{"email":"{{email}}"}""", Encoding.UTF8, "application/json");

    private static async Task<string?> CodeAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<GenesisProblem>(Ct))?.Code;

    private static async Task<string?> OutcomeAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<GroupStudentAddResult>(Ct))?.Outcome;

    private static string Students(Guid group) => $"/api/v1/groups/{group}/students";

    private static async Task<string?> StateOfAsync(HttpClient client) => (await client.GetFromJsonAsync<MeDto>("/api/v1/me", Ct))?.State;

    private Task<long> MembershipCountAsync(Guid user, Guid group) =>
        ProvisioningSeed.ScalarAsync<long>(_database, "SELECT count(*) FROM genesis.student_membership WHERE user_id = $1 AND student_group_id = $2", user, group);

    private Task<long> PendingCountAsync(string email, Guid group) =>
        ProvisioningSeed.ScalarAsync<long>(_database, "SELECT count(*) FROM genesis.pending_student_membership WHERE email = $1 AND student_group_id = $2", email, group);

    [Fact]
    public async Task AnAddInterleavedWithTheStudentsFirstSignInLinksTheNewAccountAndLeavesNoPendingRow()
    {
        var (_, _, secretary) = await ActorAsync(AppRoles.FacultySecretariat, _scenario.F1);
        var email = $"race{Guid.CreateVersion7():N}@{ProvisioningSeed.StudentDomain}";
        var add = new InterleavedAdd(() => secretary.PostAsync(Students(Group), Body(email), Ct));
        using var host = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<IUserProvisioningParticipant>(add)));
        var student = Guid.CreateVersion7();
        using var studentClient = host.CreateClient();
        studentClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", _factory.Issuer.CreateToken(student.ToString(), extraClaims: SupabaseClaims.For(email)));

        // The secretary's add starts while the student's account is inserted but not yet committed.
        (await studentClient.GetAsync("/api/v1/me", Ct)).StatusCode.Should().Be(HttpStatusCode.OK);
        var added = await add.Response!;

        (await OutcomeAsync(added)).Should().Be("linked");
        (await MembershipCountAsync(student, Group)).Should().Be(1);
        (await PendingCountAsync(email, Group)).Should().Be(0);
    }

    [Theory]
    [InlineData("two@ats@stud.ura.example")]
    [InlineData("@stud.ura.example")]
    [InlineData("no-domain@")]
    public async Task AnAddressThatNoProviderAcceptsIsRefusedAsInvalid(string email)
    {
        var (_, _, client) = await ActorAsync(AppRoles.FacultySecretariat, _scenario.F1);

        var response = await client.PostAsync(Students(Group), Body(email), Ct);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await CodeAsync(response)).Should().Be("validation.failed");
    }

    [Fact]
    public async Task AnAddressWithoutAnAccountWaitsAsPendingAndBecomesAMemberAtTheFirstSignIn()
    {
        var (secretary, _, client) = await ActorAsync(AppRoles.FacultySecretariat, _scenario.F1);
        var email = $"ana{Guid.CreateVersion7():N}@{ProvisioningSeed.StudentDomain}";

        var response = await client.PostAsync(Students(Group), Body(email.ToUpperInvariant()), Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await OutcomeAsync(response)).Should().Be("pending");
        (await PendingCountAsync(email, Group)).Should().Be(1);
        (await ProvisioningSeed.ScalarAsync<Guid>(_database, "SELECT created_by FROM genesis.pending_student_membership WHERE email = $1", email)).Should().Be(secretary);
        var listed = await client.GetFromJsonAsync<GroupStudentsDto>(Students(Group), Ct);
        listed!.Pending.Should().Equal(email);
        listed.Members.Should().BeEmpty();

        var ana = Guid.CreateVersion7();
        using var anaClient = _factory.CreateClientFor(ana, email);
        (await StateOfAsync(anaClient)).Should().Be("active");
        (await MembershipCountAsync(ana, Group)).Should().Be(1);
        (await PendingCountAsync(email, Group)).Should().Be(0);
    }

    [Fact]
    public async Task AnExistingStudentIsLinkedAtOnceAndTheirNextRequestSeesIt()
    {
        var (_, _, secretary) = await ActorAsync(AppRoles.FacultySecretariat, _scenario.F1);
        var (student, email, studentClient) = await StudentAsync();
        (await StateOfAsync(studentClient)).Should().Be("student_without_group");

        var response = await secretary.PostAsync(Students(Group), Body(email), Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await OutcomeAsync(response)).Should().Be("linked");
        (await MembershipCountAsync(student, Group)).Should().Be(1);
        (await StateOfAsync(studentClient)).Should().Be("active");
        var listed = await secretary.GetFromJsonAsync<GroupStudentsDto>(Students(Group), Ct);
        listed!.Members.Should().ContainSingle(m => m.UserId == student && m.Email == email);
        studentClient.Dispose();
    }

    [Fact]
    public async Task AddingTheSameStudentAgainReportsThatTheyAreAlreadyThere()
    {
        var (_, _, secretary) = await ActorAsync(AppRoles.FacultySecretariat, _scenario.F1);
        var (_, email, _) = await StudentAsync();
        var waiting = $"wait{Guid.CreateVersion7():N}@{ProvisioningSeed.StudentDomain}";

        await secretary.PostAsync(Students(Group), Body(email), Ct);
        await secretary.PostAsync(Students(Group), Body(waiting), Ct);

        (await OutcomeAsync(await secretary.PostAsync(Students(Group), Body(email), Ct))).Should().Be("already_linked");
        (await OutcomeAsync(await secretary.PostAsync(Students(Group), Body(waiting), Ct))).Should().Be("already_pending");
        (await PendingCountAsync(waiting, Group)).Should().Be(1);
    }

    [Fact]
    public async Task TwoSimultaneousAddsOfTheSameAddressBothSucceedAndLeaveOneRow()
    {
        var (_, _, secretary) = await ActorAsync(AppRoles.FacultySecretariat, _scenario.F1);
        var email = $"race{Guid.CreateVersion7():N}@{ProvisioningSeed.StudentDomain}";

        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => secretary.PostAsync(Students(Group), Body(email), Ct)));

        responses.Should().OnlyContain(r => r.StatusCode == HttpStatusCode.OK);
        (await PendingCountAsync(email, Group)).Should().Be(1);
    }

    [Fact]
    public async Task AStaffAddressIsRefusedWithTheDomainCode()
    {
        var (_, _, secretary) = await ActorAsync(AppRoles.FacultySecretariat, _scenario.F1);

        var response = await secretary.PostAsync(Students(Group), Body("prof@ura.example"), Ct);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await CodeAsync(response)).Should().Be("identity.invitation.domain_not_allowed");
        (await ProvisioningSeed.ScalarAsync<long>(_database, "SELECT count(*) FROM genesis.pending_student_membership")).Should().Be(0);
    }

    [Fact]
    public async Task AnAccountOnAStudentAddressThatIsNotAStudentIsRefused()
    {
        var (_, _, secretary) = await ActorAsync(AppRoles.FacultySecretariat, _scenario.F1);
        var id = Guid.CreateVersion7();
        var email = $"odd{id:N}@{ProvisioningSeed.StudentDomain}";
        await IdentitySeed.UserAsync(_database, email: email, id: id);
        await IdentitySeed.RoleAsync(_database, id, AppRoles.Teacher, _scenario.F1);

        var response = await secretary.PostAsync(Students(Group), Body(email), Ct);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await MembershipCountAsync(id, Group)).Should().Be(0);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-an-address")]
    [InlineData("two words@stud.ura.example")]
    public async Task AnInvalidAddressIsRefusedAsAValidationFailure(string email)
    {
        var (_, _, secretary) = await ActorAsync(AppRoles.FacultySecretariat, _scenario.F1);

        var response = await secretary.PostAsync(Students(Group), Body(email), Ct);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await CodeAsync(response)).Should().Be("validation.failed");
    }

    [Fact]
    public async Task TheSecretariatOfAnotherFacultySeesAMissingGroupInEveryOperation()
    {
        var (_, _, otherFaculty) = await ActorAsync(AppRoles.FacultySecretariat, _scenario.F2);
        var (student, email, _) = await StudentAsync();
        await IdentitySeed.MembershipAsync(_database, student, Group);

        (await otherFaculty.GetAsync(Students(Group), Ct)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await otherFaculty.PostAsync(Students(Group), Body(email), Ct)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await otherFaculty.DeleteAsync($"{Students(Group)}/{student}", Ct)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await otherFaculty.PostAsync($"{Students(Group)}/pending/remove", Body(email), Ct)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await MembershipCountAsync(student, Group)).Should().Be(1);

        (await otherFaculty.GetAsync(Students(Guid.CreateVersion7()), Ct)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await otherFaculty.GetAsync(Students(_groupOfF2), Ct)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task TheDeanAndTheGeneralSecretariatOnlyReadWhileTheAdministratorAlsoWrites()
    {
        var (_, _, dean) = await ActorAsync(AppRoles.DeanOffice, _scenario.F1);
        var (_, _, general) = await ActorAsync(AppRoles.GeneralSecretariat);
        var (_, _, plainGeneral) = await ActorAsync(AppRoles.GeneralSecretariat, aal: "aal1");
        var (_, _, admin) = await ActorAsync(AppRoles.Admin);
        var email = $"g{Guid.CreateVersion7():N}@{ProvisioningSeed.StudentDomain}";

        (await dean.GetAsync(Students(Group), Ct)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await dean.PostAsync(Students(Group), Body(email), Ct)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await general.GetAsync(Students(Group), Ct)).StatusCode.Should().Be(HttpStatusCode.OK);
        var generalWrite = await general.PostAsync(Students(Group), Body(email), Ct);
        generalWrite.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await CodeAsync(generalWrite)).Should().Be("auth.forbidden");
        (await plainGeneral.GetAsync(Students(Group), Ct)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await PendingCountAsync(email, Group)).Should().Be(0);

        (await admin.GetAsync(Students(_groupOfF2), Ct)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await admin.PostAsync(Students(_groupOfF2), Body(email), Ct)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await PendingCountAsync(email, _groupOfF2)).Should().Be(1);
    }

    [Fact]
    public async Task TeachersAndStudentsAreRefused()
    {
        var (_, _, teacher) = await ActorAsync(AppRoles.Teacher, _scenario.F1);
        var (_, _, student) = await StudentAsync();

        (await teacher.GetAsync(Students(Group), Ct)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await student.GetAsync(Students(Group), Ct)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await teacher.PostAsync(Students(Group), Body("x@stud.ura.example"), Ct)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task RemovingAMemberTakesThemOutOfTheGroupAndTheirNextRequestSeesIt()
    {
        var (_, _, secretary) = await ActorAsync(AppRoles.FacultySecretariat, _scenario.F1);
        var (student, _, studentClient) = await StudentAsync();
        await IdentitySeed.MembershipAsync(_database, student, Group);
        (await StateOfAsync(studentClient)).Should().Be("active");

        var response = await secretary.DeleteAsync($"{Students(Group)}/{student}", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await MembershipCountAsync(student, Group)).Should().Be(0);
        (await StateOfAsync(studentClient)).Should().Be("student_without_group");
        (await secretary.DeleteAsync($"{Students(Group)}/{student}", Ct)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        studentClient.Dispose();
    }

    [Fact]
    public async Task RemovingAPendingAddressDeletesItsRow()
    {
        var (_, _, secretary) = await ActorAsync(AppRoles.FacultySecretariat, _scenario.F1);
        var email = $"p{Guid.CreateVersion7():N}@{ProvisioningSeed.StudentDomain}";
        await ProvisioningSeed.PendingAsync(_database, email, Group);

        var response = await secretary.PostAsync($"{Students(Group)}/pending/remove", Body(email.ToUpperInvariant()), Ct);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await PendingCountAsync(email, Group)).Should().Be(0);
        (await secretary.PostAsync($"{Students(Group)}/pending/remove", Body(email), Ct)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await secretary.PostAsync($"{Students(Group)}/pending/remove", Body(string.Empty), Ct)).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    // Starts the secretary's request inside the provisioning transaction and keeps that transaction open for a while, the
    // window in which an unserialised add would see no account and write a pending row.
    private sealed class InterleavedAdd(Func<Task<HttpResponseMessage>> start) : IUserProvisioningParticipant
    {
        public Task<HttpResponseMessage>? Response { get; private set; }

        public async Task OnUserProvisionedAsync(IUnitOfWorkScope scope, ProvisionedUser user, CancellationToken ct)
        {
            Response = Task.Run(start, ct);
            await Task.Delay(TimeSpan.FromMilliseconds(700), ct);
        }
    }
}
