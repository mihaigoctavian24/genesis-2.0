using System.Net;
using System.Text;
using Genesis.Api.Infrastructure.Auth;
using Genesis.Contracts.Errors;
using Genesis.Contracts.Identity;
using Genesis.Database.Tests.Identity.Infrastructure;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Identity;

/// <summary>
/// SRS-IAM-08, SRS-IAM-05 and D-15: suspension, reactivation and deactivation take effect on the account's next request,
/// keep the roles and the audit history, never touch oneself or the last active administrator, and stay out of reach of
/// the general secretariat for accounts of higher authority.
/// </summary>
public sealed class SRS_IAM_08_UserStatusTests(PostgresFixture postgres, RedisFixture redis) : IAsyncLifetime
{
    private TestDatabase _database = null!;
    private Scenario _scenario = null!;
    private IdentityApiFactory _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _database = await postgres.CloneAsync(nameof(SRS_IAM_08_UserStatusTests));
        _scenario = await ScenarioBuilder.BuildAsync(_database);
        await ProvisioningSeed.InstitutionAsync(_database);
        _factory = new IdentityApiFactory(_database, redis.ConnectionString);
    }

    public async ValueTask DisposeAsync()
    {
        _factory.Dispose();
        await _database.DisposeAsync();
    }

    private async Task<(Guid Id, string Email, HttpClient Client)> ActorAsync(string role, Guid? faculty = null, string aal = "aal2")
    {
        var id = Guid.CreateVersion7();
        var email = $"{id:N}@ura.example";
        await IdentitySeed.UserAsync(_database, email: email, id: id);
        await IdentitySeed.RoleAsync(_database, id, role, faculty);
        return (id, email, _factory.CreateClientFor(id, email, aal));
    }

    private static StringContent Reason(string reason) => new($$"""{"reason":"{{reason}}"}""", Encoding.UTF8, "application/json");

    private static async Task<string?> CodeAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<GenesisProblem>(Ct))?.Code;

    private Task<string?> StatusOfAsync(Guid user) => ProvisioningSeed.ScalarAsync<string>(_database, "SELECT status FROM genesis.app_user WHERE id = $1", user);

    [Fact]
    public async Task Deactivation_keeps_the_roles_and_the_history_and_ends_the_access_at_once_and_reactivation_restores_it()
    {
        var (_, _, admin) = await ActorAsync(AppRoles.Admin);
        var (teacher, email, _) = await ActorAsync(AppRoles.Teacher, _scenario.F1);
        using var teacherClient = _factory.CreateClientFor(teacher, email);
        (await teacherClient.PatchAsync("/api/v1/me", new StringContent("""{"language":"en"}""", Encoding.UTF8, "application/json"), Ct)).StatusCode.Should().Be(HttpStatusCode.OK);
        var auditBefore = await ProvisioningSeed.ScalarAsync<long>(_database, "SELECT count(*) FROM genesis.audit_event WHERE entity = 'app_user' AND entity_id = $1", teacher);
        auditBefore.Should().BeGreaterThan(0);

        var response = await admin.PostAsync($"/api/v1/users/{teacher}/deactivate", Reason("plecat"), Ct);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await StatusOfAsync(teacher)).Should().Be("deactivated");
        (await ProvisioningSeed.ScalarAsync<string>(_database, "SELECT status_reason FROM genesis.app_user WHERE id = $1", teacher)).Should().Be("plecat");
        (await ProvisioningSeed.ScalarAsync<DateTime?>(_database, "SELECT deactivated_at FROM genesis.app_user WHERE id = $1", teacher)).Should().NotBeNull();
        (await ProvisioningSeed.ScalarAsync<long>(_database, "SELECT count(*) FROM genesis.role_assignment WHERE user_id = $1", teacher)).Should().Be(1);
        (await ProvisioningSeed.ScalarAsync<long>(_database, "SELECT count(*) FROM genesis.audit_event WHERE entity = 'app_user' AND entity_id = $1", teacher)).Should().BeGreaterThan(auditBefore);

        var refused = await teacherClient.GetAsync("/api/v1/me", Ct);
        refused.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await CodeAsync(refused)).Should().Be("identity.not_provisioned");

        var shown = await admin.GetFromJsonAsync<UserDto>($"/api/v1/users/{teacher}", Ct);
        shown!.Status.Should().Be("deactivated");
        shown.Roles.Should().ContainSingle();

        var back = await admin.PostAsync($"/api/v1/users/{teacher}/reactivate", null, Ct);
        back.StatusCode.Should().Be(HttpStatusCode.OK, because: await back.Content.ReadAsStringAsync(Ct));
        (await back.Content.ReadFromJsonAsync<UserDto>(Ct))!.Status.Should().Be("active");
        back.Headers.ETag.Should().NotBeNull();
        (await ProvisioningSeed.ScalarAsync<DateTime?>(_database, "SELECT deactivated_at FROM genesis.app_user WHERE id = $1", teacher)).Should().BeNull();
        (await teacherClient.GetAsync("/api/v1/me", Ct)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Suspension_keeps_the_roles_refuses_the_next_request_and_can_be_lifted()
    {
        var (_, _, admin) = await ActorAsync(AppRoles.Admin);
        var (student, email, _) = await ActorAsync(AppRoles.Student);
        using var studentClient = _factory.CreateClientFor(student, email);
        (await studentClient.GetAsync("/api/v1/me", Ct)).StatusCode.Should().Be(HttpStatusCode.OK);

        var response = await admin.PostAsync($"/api/v1/users/{student}/suspend", Reason("anchetă"), Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        (await response.Content.ReadFromJsonAsync<UserDto>(Ct))!.Status.Should().Be("suspended");
        (await studentClient.GetAsync("/api/v1/me", Ct)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ProvisioningSeed.ScalarAsync<long>(_database, "SELECT count(*) FROM genesis.role_assignment WHERE user_id = $1", student)).Should().Be(1);

        (await admin.PostAsync($"/api/v1/users/{student}/reactivate", null, Ct)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await studentClient.GetAsync("/api/v1/me", Ct)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ProvisioningSeed.ScalarAsync<string?>(_database, "SELECT status_reason FROM genesis.app_user WHERE id = $1", student)).Should().BeNull();
    }

    [Fact]
    public async Task Nobody_suspends_or_deactivates_themselves()
    {
        var (admin, _, client) = await ActorAsync(AppRoles.Admin);
        var (_, _, _) = await ActorAsync(AppRoles.Admin);

        foreach (var action in new[] { "suspend", "deactivate", "reactivate" })
        {
            var response = await client.PostAsync($"/api/v1/users/{admin}/{action}", null, Ct);
            response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await CodeAsync(response)).Should().Be("identity.user.role_not_assignable");
        }

        (await StatusOfAsync(admin)).Should().Be("active");
    }

    [Theory]
    [InlineData("suspend")]
    [InlineData("deactivate")]
    public async Task Two_administrators_cannot_remove_each_other_at_once(string action)
    {
        for (var round = 0; round < 5; round++)
        {
            var (a, _, clientA) = await ActorAsync(AppRoles.Admin);
            var (b, _, clientB) = await ActorAsync(AppRoles.Admin);
            await IdentitySeed.ExecAsync(
                _database,
                "UPDATE genesis.app_user SET status = 'suspended', deactivated_at = NULL WHERE id IN (SELECT user_id FROM genesis.role_assignment WHERE role = 'admin') AND id NOT IN ($1, $2)",
                a,
                b);

            var results = await Task.WhenAll(
                clientA.PostAsync($"/api/v1/users/{b}/{action}", null, Ct),
                clientB.PostAsync($"/api/v1/users/{a}/{action}", null, Ct));

            results.Select(r => (int)r.StatusCode).Order().Should().Equal(
                action == "suspend" ? [200, 409] : [204, 409]);
            (await CodeAsync(results.Single(r => r.StatusCode == HttpStatusCode.Conflict))).Should().Be("identity.user.last_admin");
            (await ProvisioningSeed.ScalarAsync<long>(_database, "SELECT count(*) FROM genesis.app_user WHERE id IN ($1, $2) AND status = 'active'", a, b)).Should().Be(1);
        }
    }

    [Fact]
    public async Task The_general_secretariat_manages_ordinary_accounts_but_not_administrators_or_peers()
    {
        var (_, _, sg) = await ActorAsync(AppRoles.GeneralSecretariat);
        var (admin, _, _) = await ActorAsync(AppRoles.Admin);
        var (peer, _, _) = await ActorAsync(AppRoles.GeneralSecretariat);
        var (teacher, _, _) = await ActorAsync(AppRoles.Teacher, _scenario.F1);

        foreach (var elevated in new[] { admin, peer })
        {
            var response = await sg.PostAsync($"/api/v1/users/{elevated}/suspend", null, Ct);
            response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await CodeAsync(response)).Should().Be("identity.user.role_not_assignable");
            (await StatusOfAsync(elevated)).Should().Be("active");
        }

        (await sg.PostAsync($"/api/v1/users/{teacher}/suspend", null, Ct)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await StatusOfAsync(teacher)).Should().Be("suspended");
    }

    [Fact]
    public async Task A_status_that_does_not_allow_the_change_is_a_conflict_and_a_long_reason_or_unknown_user_is_refused()
    {
        var (_, _, admin) = await ActorAsync(AppRoles.Admin);
        var (active, _, _) = await ActorAsync(AppRoles.Teacher, _scenario.F1);
        var (gone, _, _) = await ActorAsync(AppRoles.Teacher, _scenario.F1);
        (await admin.PostAsync($"/api/v1/users/{gone}/deactivate", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        foreach (var (user, action) in new[] { (active, "reactivate"), (gone, "suspend"), (gone, "deactivate") })
        {
            var response = await admin.PostAsync($"/api/v1/users/{user}/{action}", null, Ct);
            response.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await CodeAsync(response)).Should().Be("identity.user.invalid_transition");
        }

        var tooLong = await admin.PostAsync($"/api/v1/users/{active}/suspend", Reason(new string('x', 501)), Ct);
        tooLong.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await admin.PostAsync($"/api/v1/users/{Guid.CreateVersion7()}/suspend", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await StatusOfAsync(active)).Should().Be("active");
    }
}
