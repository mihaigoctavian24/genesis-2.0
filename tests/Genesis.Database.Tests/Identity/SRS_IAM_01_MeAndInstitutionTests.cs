using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Genesis.Api.Infrastructure.Auth;
using Genesis.Contracts.Errors;
using Genesis.Contracts.Identity;
using Genesis.Database.Tests.Identity.Infrastructure;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Identity;

/// <summary>
/// SRS-IAM-01 and D-16: <c>GET/PATCH /me</c> describe and change only the caller's own account, and <c>/institution</c> is
/// readable by anyone with exactly its six public fields and writable only by an administrator in a second-factor session.
/// </summary>
public sealed class SRS_IAM_01_MeAndInstitutionTests(PostgresFixture postgres) : IAsyncLifetime
{
    private TestDatabase _database = null!;
    private Scenario _scenario = null!;
    private IdentityApiFactory _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _database = await postgres.CloneAsync(nameof(SRS_IAM_01_MeAndInstitutionTests));
        _scenario = await ScenarioBuilder.BuildAsync(_database);
        await ProvisioningSeed.InstitutionAsync(_database);
        _factory = new IdentityApiFactory(_database);
    }

    public async ValueTask DisposeAsync()
    {
        _factory.Dispose();
        await _database.DisposeAsync();
    }

    private async Task<(Guid User, string Email)> UserWithAsync(string? role, Guid? faculty = null)
    {
        var user = Guid.CreateVersion7();
        var email = $"{user:N}@ura.example";
        await IdentitySeed.UserAsync(_database, email: email, id: user);
        if (role is not null)
        {
            await IdentitySeed.RoleAsync(_database, user, role, faculty);
        }

        return (user, email);
    }

    private static StringContent Json(string body) => new(body, Encoding.UTF8, "application/json");

    [Fact]
    public async Task A_general_secretariat_in_aal1_sees_the_raw_roles_and_that_a_second_factor_is_required()
    {
        var (user, email) = await UserWithAsync(AppRoles.GeneralSecretariat);

        var me = await _factory.CreateClientFor(user, email, "aal1").GetFromJsonAsync<MeDto>("/api/v1/me", Ct);

        me!.Id.Should().Be(user);
        me.Roles.Should().ContainSingle().Which.Role.Should().Be("general_secretariat");
        me.Mfa.Should().Be(new MfaDto(true, "aal1"));
        me.State.Should().Be("active");
        me.TeacherId.Should().BeNull();
        me.Status.Should().Be("active");
        me.Language.Should().Be("ro");
    }

    [Fact]
    public async Task An_administrator_in_aal2_reports_aal2()
    {
        var (user, email) = await UserWithAsync(AppRoles.Admin);

        var me = await _factory.CreateClientFor(user, email, "aal2").GetFromJsonAsync<MeDto>("/api/v1/me", Ct);

        me!.Mfa.Should().Be(new MfaDto(true, "aal2"));
    }

    [Fact]
    public async Task A_teacher_without_elevated_roles_does_not_need_a_second_factor_and_shows_the_linked_teacher_id()
    {
        var (user, email) = await UserWithAsync(AppRoles.Teacher, _scenario.F1);
        var teacher = await ProvisioningSeed.TeacherAsync(_database, "linked@ura.example", _scenario.F1);
        await IdentitySeed.ExecAsync(_database, "UPDATE genesis.teacher SET user_id = $1 WHERE id = $2", user, teacher);

        var me = await _factory.CreateClientFor(user, email).GetFromJsonAsync<MeDto>("/api/v1/me", Ct);

        me!.TeacherId.Should().Be(teacher);
        me.Mfa.Required.Should().BeFalse();
        me.Roles.Should().ContainSingle().Which.FacultyId.Should().Be(_scenario.F1);
    }

    [Fact]
    public async Task A_student_without_a_group_is_told_so_and_with_a_group_is_active()
    {
        var (user, email) = await UserWithAsync(AppRoles.Student);

        var without = await _factory.CreateClientFor(user, email).GetFromJsonAsync<MeDto>("/api/v1/me", Ct);
        without!.State.Should().Be("student_without_group");
        without.StudentGroups.Should().BeEmpty();

        await IdentitySeed.MembershipAsync(_database, user, _scenario.LeafGroup);
        var with = await _factory.CreateClientFor(user, email).GetFromJsonAsync<MeDto>("/api/v1/me", Ct);
        with!.State.Should().Be("active");
        with.StudentGroups.Should().Equal(_scenario.LeafGroup);
    }

    [Fact]
    public async Task Patch_me_changes_the_language_and_the_display_name_and_persists_them()
    {
        var (user, email) = await UserWithAsync(AppRoles.Teacher, _scenario.F1);
        using var client = _factory.CreateClientFor(user, email);

        var response = await client.PatchAsync("/api/v1/me", Json("""{"language":"en","displayName":"  Ana Pop  "}"""), Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        var me = await response.Content.ReadFromJsonAsync<MeDto>(Ct);
        me!.Language.Should().Be("en");
        me.DisplayName.Should().Be("Ana Pop");
        var again = await client.GetFromJsonAsync<MeDto>("/api/v1/me", Ct);
        again!.Language.Should().Be("en");
        again.DisplayName.Should().Be("Ana Pop");
    }

    [Theory]
    [InlineData("""{"language":"fr"}""", "language")]
    [InlineData("""{"displayName":"   "}""", "displayName")]
    public async Task Patch_me_refuses_invalid_values_with_validation_failed(string body, string field)
    {
        var (user, email) = await UserWithAsync(AppRoles.Teacher, _scenario.F1);

        var response = await _factory.CreateClientFor(user, email).PatchAsync("/api/v1/me", Json(body), Ct);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        var problem = await response.Content.ReadFromJsonAsync<GenesisProblem>(Ct);
        problem!.Code.Should().Be("validation.failed");
        problem.Errors.Should().ContainKey(field);
    }

    [Fact]
    public async Task Patch_me_refuses_members_it_does_not_know_and_leaves_the_account_alone()
    {
        var (user, email) = await UserWithAsync(AppRoles.Teacher, _scenario.F1);

        var response = await _factory.CreateClientFor(user, email).PatchAsync("/api/v1/me", Json("""{"email":"x@ura.example"}"""), Ct);

        ((int)response.StatusCode).Should().BeInRange(400, 422);
        response.IsSuccessStatusCode.Should().BeFalse();
        (await ProvisioningSeed.ScalarAsync<string>(_database, "SELECT email FROM genesis.app_user WHERE id = $1", user)).Should().Be(email);
    }

    [Fact]
    public async Task Get_institution_is_anonymous_with_exactly_the_six_public_fields_and_an_etag()
    {
        using var anonymous = _factory.CreateClient();

        var response = await anonymous.GetAsync("/api/v1/institution", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.ETag.Should().NotBeNull();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        document.RootElement.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo(
            ["name", "shortName", "logoUrl", "allowedEmailDomains", "studentEmailDomains", "timeZone"]);
        document.RootElement.GetProperty("timeZone").GetString().Should().Be("Europe/Bucharest");
        document.RootElement.GetProperty("allowedEmailDomains").EnumerateArray().Select(e => e.GetString()).Should().BeEquivalentTo(
            [ProvisioningSeed.StaffDomain, ProvisioningSeed.StudentDomain]);
    }

    private static InstitutionUpdate Update(string[]? allowed = null, string[]? students = null, string? logo = null) =>
        new("Universitatea Test", "UT", logo, allowed ?? ["ura.example", "stud.ura.example"], students ?? ["stud.ura.example"]);

    private async Task<string> CurrentTagAsync()
    {
        using var anonymous = _factory.CreateClient();
        return (await anonymous.GetAsync("/api/v1/institution", Ct)).Headers.ETag!.ToString();
    }

    private static HttpRequestMessage Put(InstitutionUpdate body, string? ifMatch)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, "/api/v1/institution") { Content = JsonContent.Create(body) };
        if (ifMatch is not null)
        {
            request.Headers.IfMatch.Add(EntityTagHeaderValue.Parse(ifMatch));
        }

        return request;
    }

    [Fact]
    public async Task An_administrator_in_aal2_with_if_match_updates_the_institution_and_gets_a_new_tag()
    {
        var (admin, email) = await UserWithAsync(AppRoles.Admin);
        var tag = await CurrentTagAsync();

        var response = await _factory.CreateClientFor(admin, email, "aal2").SendAsync(Put(Update(), tag), Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        (await response.Content.ReadFromJsonAsync<InstitutionDto>(Ct))!.Name.Should().Be("Universitatea Test");
        response.Headers.ETag!.ToString().Should().NotBe(tag);
        (await CurrentTagAsync()).Should().Be(response.Headers.ETag.ToString());
    }

    [Fact]
    public async Task An_administrator_in_aal1_gets_auth_mfa_required()
    {
        var (admin, email) = await UserWithAsync(AppRoles.Admin);

        var response = await _factory.CreateClientFor(admin, email, "aal1").SendAsync(Put(Update(), await CurrentTagAsync()), Ct);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await response.Content.ReadFromJsonAsync<GenesisProblem>(Ct))!.Code.Should().Be("auth.mfa_required");
    }

    [Fact]
    public async Task A_general_secretariat_in_aal2_is_forbidden()
    {
        var (user, email) = await UserWithAsync(AppRoles.GeneralSecretariat);

        var response = await _factory.CreateClientFor(user, email, "aal2").SendAsync(Put(Update(), await CurrentTagAsync()), Ct);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_missing_if_match_is_428_and_a_stale_one_is_412_with_the_current_tag()
    {
        var (admin, email) = await UserWithAsync(AppRoles.Admin);
        using var client = _factory.CreateClientFor(admin, email, "aal2");

        var missing = await client.SendAsync(Put(Update(), null), Ct);
        missing.StatusCode.Should().Be(HttpStatusCode.PreconditionRequired);

        var stale = await client.SendAsync(Put(Update(), "\"stale\""), Ct);
        stale.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
        stale.Headers.ETag!.ToString().Should().Be(await CurrentTagAsync());
    }

    [Theory]
    [InlineData("studentEmailDomains")]
    [InlineData("allowedEmailDomains")]
    public async Task Student_domains_outside_the_allowed_ones_or_no_allowed_domain_at_all_is_validation_failed(string field)
    {
        var (admin, email) = await UserWithAsync(AppRoles.Admin);
        var body = field == "studentEmailDomains" ? Update(students: ["other.example"]) : Update(allowed: [], students: []);

        var response = await _factory.CreateClientFor(admin, email, "aal2").SendAsync(Put(body, await CurrentTagAsync()), Ct);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        var problem = await response.Content.ReadFromJsonAsync<GenesisProblem>(Ct);
        problem!.Code.Should().Be("validation.failed");
        problem.Errors.Should().ContainKey(field);
    }

    [Fact]
    public async Task One_domain_shared_by_staff_and_students_is_refused_with_a_clear_message()
    {
        var (admin, email) = await UserWithAsync(AppRoles.Admin);
        var body = Update(allowed: ["ura.example"], students: ["ura.example"]);

        var response = await _factory.CreateClientFor(admin, email, "aal2").SendAsync(Put(body, await CurrentTagAsync()), Ct);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        var problem = await response.Content.ReadFromJsonAsync<GenesisProblem>(Ct);
        problem!.Errors!["studentEmailDomains"].Should().ContainSingle().Which.Should().Contain("shared by staff and students");
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:image/png;base64,AAAA")]
    [InlineData("http://ura.example/logo.png")]
    [InlineData("/logo.png")]
    [InlineData("https://user:pass@ura.example/logo.png")]
    public async Task A_logo_that_is_not_an_absolute_https_address_is_refused(string logo)
    {
        var (admin, email) = await UserWithAsync(AppRoles.Admin);

        var response = await _factory.CreateClientFor(admin, email, "aal2").SendAsync(Put(Update(logo: logo), await CurrentTagAsync()), Ct);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await response.Content.ReadFromJsonAsync<GenesisProblem>(Ct))!.Errors.Should().ContainKey("logoUrl");
    }

    [Fact]
    public async Task A_logo_longer_than_2048_characters_is_refused_and_a_plain_https_one_is_kept()
    {
        var (admin, email) = await UserWithAsync(AppRoles.Admin);
        using var client = _factory.CreateClientFor(admin, email, "aal2");

        var tooLong = await client.SendAsync(Put(Update(logo: "https://ura.example/" + new string('a', 2048)), await CurrentTagAsync()), Ct);
        var fine = await client.SendAsync(Put(Update(logo: "https://ura.example/logo.png"), await CurrentTagAsync()), Ct);

        tooLong.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        fine.StatusCode.Should().Be(HttpStatusCode.OK, because: await fine.Content.ReadAsStringAsync(Ct));
        (await fine.Content.ReadFromJsonAsync<InstitutionDto>(Ct))!.LogoUrl.Should().Be("https://ura.example/logo.png");
    }
}
