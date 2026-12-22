using System.Net;
using Genesis.Api.Infrastructure.Auth;
using Genesis.Database.Tests.Identity.Infrastructure;
using Genesis.Database.Tests.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Genesis.Database.Tests.Identity;

/// <summary>
/// SRS-IAM-05 and SRS-IAM-10: the RLS context and the caller context are built from the database snapshot and the
/// <c>aal</c> claim of a real signed token, through the real JwtBearer pipeline. The admin and general secretariat roles
/// count only in a second-factor session.
/// </summary>
public sealed class SRS_IAM_05_RlsContextTests(PostgresFixture postgres, RedisFixture redis) : IAsyncLifetime
{
    private TestDatabase _database = null!;
    private Scenario _scenario = null!;
    private IdentityApiFactory _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _database = await postgres.CloneAsync(nameof(SRS_IAM_05_RlsContextTests));
        _scenario = await ScenarioBuilder.BuildAsync(_database);
        _factory = new IdentityApiFactory(_database, redis.ConnectionString);
    }

    public async ValueTask DisposeAsync()
    {
        _factory.Dispose();
        await _database.DisposeAsync();
    }

    private static async Task<IdentityApiFactory.RlsProbe> ProbeAsync(HttpClient client)
    {
        var response = await client.GetAsync("/api/v1/__test/rls", Ct);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<IdentityApiFactory.RlsProbe>(Ct))!;
    }

    private async Task<(Guid User, string Email)> AdminAndSecretariatAsync()
    {
        var user = await IdentitySeed.UserAsync(_database);
        await IdentitySeed.RoleAsync(_database, user, AppRoles.Admin);
        await IdentitySeed.RoleAsync(_database, user, AppRoles.FacultySecretariat, _scenario.F1);
        return (user, $"{user:N}@ura.example");
    }

    [Fact]
    public async Task A_second_factor_session_keeps_admin_and_the_faculty_scope()
    {
        var (user, email) = await AdminAndSecretariatAsync();

        var probe = await ProbeAsync(_factory.CreateClientFor(user, email, "aal2"));

        probe.Roles.Should().BeEquivalentTo([AppRoles.Admin, AppRoles.FacultySecretariat]);
        probe.FacultyIds.Should().Equal(_scenario.F1);
    }

    [Fact]
    public async Task A_first_factor_session_loses_admin_but_keeps_the_faculty_role()
    {
        var (user, email) = await AdminAndSecretariatAsync();

        var probe = await ProbeAsync(_factory.CreateClientFor(user, email, "aal1"));

        probe.Roles.Should().Equal(AppRoles.FacultySecretariat);
        probe.FacultyIds.Should().Equal(_scenario.F1);
    }

    [Fact]
    public async Task A_token_without_an_aal_claim_counts_as_aal1()
    {
        var (user, email) = await AdminAndSecretariatAsync();

        var probe = await ProbeAsync(_factory.CreateClientWithoutAal(user, email));

        probe.Roles.Should().Equal(AppRoles.FacultySecretariat);
    }

    [Fact]
    public async Task Only_faculty_secretariat_and_dean_office_roles_contribute_faculties()
    {
        var user = await IdentitySeed.UserAsync(_database);
        await IdentitySeed.RoleAsync(_database, user, AppRoles.Teacher);
        await IdentitySeed.RoleAsync(_database, user, AppRoles.DeanOffice, _scenario.F2);

        var probe = await ProbeAsync(_factory.CreateClientFor(user, $"{user:N}@ura.example"));

        probe.Roles.Should().BeEquivalentTo([AppRoles.Teacher, AppRoles.DeanOffice]);
        probe.FacultyIds.Should().Equal(_scenario.F2);
    }

    [Theory]
    [InlineData("suspended")]
    [InlineData("deactivated")]
    public async Task A_suspended_or_deactivated_user_never_reaches_a_context_because_the_gate_refuses_first(string status)
    {
        var user = await IdentitySeed.UserAsync(_database, status);
        await IdentitySeed.RoleAsync(_database, user, AppRoles.FacultySecretariat, _scenario.F1);

        var response = await _factory.CreateClientFor(user, $"{user:N}@ura.example", "aal2").GetAsync("/api/v1/__test/rls", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_user_without_an_account_is_refused_and_the_roles_come_from_the_database_not_the_token()
    {
        var user = Guid.CreateVersion7();

        var response = await _factory.CreateClientFor(user, "nobody@ura.example", "aal2").GetAsync("/api/v1/__test/rls", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task The_database_session_carries_the_effective_roles_faculties_and_user()
    {
        var (user, email) = await AdminAndSecretariatAsync();

        var aal1 = await ProbeAsync(_factory.CreateClientFor(user, email, "aal1"));
        var aal2 = await ProbeAsync(_factory.CreateClientFor(user, email, "aal2"));

        Elements(aal1.SettingRoles).Should().Equal(AppRoles.FacultySecretariat);
        Elements(aal1.SettingFacultyIds).Should().Equal(_scenario.F1.ToString());
        aal1.SettingUserId.Should().Be(user.ToString());
        Elements(aal2.SettingRoles).Should().BeEquivalentTo([AppRoles.Admin, AppRoles.FacultySecretariat]);
    }

    [Fact]
    public async Task A_student_without_a_group_is_recognised_from_the_snapshot()
    {
        var student = await IdentitySeed.UserAsync(_database);
        await IdentitySeed.RoleAsync(_database, student, AppRoles.Student);
        var grouped = await IdentitySeed.UserAsync(_database);
        await IdentitySeed.RoleAsync(_database, grouped, AppRoles.Student);
        await IdentitySeed.MembershipAsync(_database, grouped, _scenario.LeafGroup);

        (await WithoutGroupAsync(student)).Should().BeTrue();
        (await WithoutGroupAsync(grouped)).Should().BeFalse();
    }

    [Fact]
    public async Task Has_role_and_faculty_ids_follow_the_effective_roles_and_the_aal_claim()
    {
        var (user, _) = await AdminAndSecretariatAsync();

        using (var aal1 = Caller(user, "aal1"))
        {
            (await aal1.Caller.HasRoleAsync(AppRoles.Admin, null, Ct)).Should().BeFalse();
            (await aal1.Caller.HasRawRoleAsync(AppRoles.Admin, Ct)).Should().BeTrue();
            (await aal1.Caller.HasRoleAsync(AppRoles.FacultySecretariat, _scenario.F1, Ct)).Should().BeTrue();
            (await aal1.Caller.HasRoleAsync(AppRoles.FacultySecretariat, _scenario.F2, Ct)).Should().BeFalse();
            (await aal1.Caller.FacultyIdsForAsync(AppRoles.FacultySecretariat, Ct)).Should().Equal(_scenario.F1);
            aal1.Caller.IsAal2.Should().BeFalse();
            aal1.Caller.TokenEmail.Should().Be("probe@ura.example");
        }

        using var aal2 = Caller(user, "aal2");
        (await aal2.Caller.HasRoleAsync(AppRoles.Admin, null, Ct)).Should().BeTrue();
        (await aal2.Caller.HasRoleAsync(AppRoles.Admin, _scenario.F2, Ct)).Should().BeTrue();
        aal2.Caller.IsAal2.Should().BeTrue();
    }

    [Fact]
    public async Task A_teacher_grant_without_a_faculty_holds_in_no_faculty()
    {
        var teacher = await IdentitySeed.UserAsync(_database);
        await IdentitySeed.RoleAsync(_database, teacher, AppRoles.Teacher);

        using var scope = Caller(teacher, "aal2");

        (await scope.Caller.HasRoleAsync(AppRoles.Teacher, null, Ct)).Should().BeTrue();
        (await scope.Caller.HasRoleAsync(AppRoles.Teacher, _scenario.F1, Ct)).Should().BeFalse();
    }

    [Fact]
    public async Task WR08_A_general_secretariat_grant_without_a_faculty_holds_in_every_faculty()
    {
        var user = await IdentitySeed.UserAsync(_database);
        await IdentitySeed.RoleAsync(_database, user, AppRoles.GeneralSecretariat);

        using var scope = Caller(user, "aal2");

        (await scope.Caller.HasRoleAsync(AppRoles.GeneralSecretariat, _scenario.F1, Ct)).Should().BeTrue();
        (await scope.Caller.HasRoleAsync(AppRoles.GeneralSecretariat, _scenario.F2, Ct)).Should().BeTrue();
    }

    [Fact]
    public async Task WR08_A_faculty_secretariat_grant_holds_only_in_its_own_faculty()
    {
        var user = await IdentitySeed.UserAsync(_database);
        await IdentitySeed.RoleAsync(_database, user, AppRoles.FacultySecretariat, _scenario.F1);

        using var scope = Caller(user, "aal1");

        (await scope.Caller.HasRoleAsync(AppRoles.FacultySecretariat, null, Ct)).Should().BeTrue();
        (await scope.Caller.HasRoleAsync(AppRoles.FacultySecretariat, _scenario.F1, Ct)).Should().BeTrue();
        (await scope.Caller.HasRoleAsync(AppRoles.FacultySecretariat, _scenario.F2, Ct)).Should().BeFalse();
    }

    // The session setting is a PostgreSQL array literal whose elements may be quoted.
    private static string[] Elements(string array) =>
        array.Trim('{', '}').Split(',', StringSplitOptions.RemoveEmptyEntries).Select(e => e.Trim('"')).ToArray();

    private async Task<bool> WithoutGroupAsync(Guid user)
    {
        using var scope = Caller(user, "aal1");
        return await scope.Caller.IsStudentWithoutGroupAsync(Ct);
    }

    private CallerScope Caller(Guid user, string aal) => new(_factory, user, aal);

    private sealed class CallerScope : IDisposable
    {
        private readonly IServiceScope _scope;

        public CallerScope(IdentityApiFactory factory, Guid user, string aal)
        {
            _scope = factory.Services.CreateScope();
            var http = new DefaultHttpContext();
            http.User = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(
                [
                    new System.Security.Claims.Claim("sub", user.ToString()),
                    new System.Security.Claims.Claim("aal", aal),
                    new System.Security.Claims.Claim("email", "probe@ura.example"),
                ],
                "test"));
            _scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = http;
            Caller = _scope.ServiceProvider.GetRequiredService<ICallerContext>();
        }

        public ICallerContext Caller { get; }

        public void Dispose() => _scope.Dispose();
    }
}
