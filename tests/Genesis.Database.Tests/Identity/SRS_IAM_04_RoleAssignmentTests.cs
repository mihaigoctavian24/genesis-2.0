using System.Net;
using System.Net.Http.Headers;
using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.RateLimiting;
using Genesis.Contracts;
using Genesis.Contracts.Errors;
using Genesis.Contracts.Identity;
using Genesis.Database.Tests.Identity.Infrastructure;
using Genesis.Database.Tests.Infrastructure;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;

namespace Genesis.Database.Tests.Identity;

/// <summary>
/// SRS-IAM-04, SRS-IAM-05, D-14 and TH-43: roles are replaced as a whole with a precondition, take effect on the target's
/// next request, can be granted only as P12.8 allows, are never changed on oneself, and never remove the last active
/// administrator even under concurrent requests.
/// </summary>
public sealed class SRS_IAM_04_RoleAssignmentTests(PostgresFixture postgres, RedisFixture redis) : IAsyncLifetime
{
    private TestDatabase _database = null!;
    private Scenario _scenario = null!;
    private IdentityApiFactory _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _database = await postgres.CloneAsync(nameof(SRS_IAM_04_RoleAssignmentTests));
        _scenario = await ScenarioBuilder.BuildAsync(_database);
        await ProvisioningSeed.InstitutionAsync(_database);
        _factory = new IdentityApiFactory(_database, redis.ConnectionString);
    }

    public async ValueTask DisposeAsync()
    {
        _factory.Dispose();
        await _database.DisposeAsync();
    }

    private async Task<(Guid Id, string Email, HttpClient Client)> ActorAsync(string? role, Guid? faculty = null, string aal = "aal2")
    {
        var id = Guid.CreateVersion7();
        var email = $"{id:N}@ura.example";
        await IdentitySeed.UserAsync(_database, email: email, id: id);
        if (role is not null)
        {
            await IdentitySeed.RoleAsync(_database, id, role, faculty);
        }

        return (id, email, _factory.CreateClientFor(id, email, aal));
    }

    private static async Task<string> ETagAsync(HttpClient client, Guid user)
    {
        var response = await client.GetAsync($"/api/v1/users/{user}", Ct);
        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        return response.Headers.ETag!.ToString();
    }

    private static async Task<HttpResponseMessage> PutRolesAsync(HttpClient client, Guid user, string? etag, params RoleGrantDto[] roles)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/users/{user}/roles") { Content = JsonContent.Create(new UserRolesUpdate(roles)) };
        if (etag is not null)
        {
            request.Headers.IfMatch.Add(etag == "*" ? EntityTagHeaderValue.Any : EntityTagHeaderValue.Parse(etag));
        }

        return await client.SendAsync(request, Ct);
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<GenesisProblem>(Ct))?.Code;

    private static RoleGrantDto Grant(string role, Guid? faculty = null) => new(role, faculty, null);

    [Fact]
    public async Task Replacing_the_roles_keeps_unchanged_rows_adds_new_ones_removes_the_rest_and_returns_a_new_tag()
    {
        var (_, _, admin) = await ActorAsync(AppRoles.Admin);
        var (target, _, _) = await ActorAsync(AppRoles.Teacher, _scenario.F1);
        await IdentitySeed.RoleAsync(_database, target, AppRoles.DeanOffice, _scenario.F2);
        var kept = await ProvisioningSeed.ScalarAsync<Guid>(_database, "SELECT id FROM genesis.role_assignment WHERE user_id = $1 AND role = 'teacher'", target);
        var tag = await ETagAsync(admin, target);

        var response = await PutRolesAsync(admin, target, tag, Grant(AppRoles.Teacher, _scenario.F1), Grant(AppRoles.FacultySecretariat, _scenario.F1));

        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        response.Headers.ETag!.ToString().Should().NotBe(tag);
        var user = await response.Content.ReadFromJsonAsync<UserDto>(Ct);
        user!.Roles.Select(r => r.Role).Should().BeEquivalentTo(AppRoles.Teacher, AppRoles.FacultySecretariat);
        (await ProvisioningSeed.ScalarAsync<long>(_database, "SELECT count(*) FROM genesis.role_assignment WHERE user_id = $1", target)).Should().Be(2);
        (await ProvisioningSeed.ScalarAsync<Guid>(_database, "SELECT id FROM genesis.role_assignment WHERE user_id = $1 AND role = 'teacher'", target)).Should().Be(kept);
        (await ProvisioningSeed.ScalarAsync<long>(_database, "SELECT count(*) FROM genesis.audit_event WHERE entity = 'role_assignment'")).Should().BeGreaterThanOrEqualTo(2);
        (await ETagAsync(admin, target)).Should().Be(response.Headers.ETag.ToString());
    }

    [Fact]
    public async Task A_stale_tag_is_refused_with_412_and_a_missing_one_with_428()
    {
        var (_, _, admin) = await ActorAsync(AppRoles.Admin);
        var (target, _, _) = await ActorAsync(AppRoles.Teacher, _scenario.F1);
        var tag = await ETagAsync(admin, target);
        (await PutRolesAsync(admin, target, tag, Grant(AppRoles.Teacher, _scenario.F1), Grant(AppRoles.Student))).StatusCode.Should().Be(HttpStatusCode.OK);

        var stale = await PutRolesAsync(admin, target, tag, Grant(AppRoles.Teacher, _scenario.F1));
        var missing = await PutRolesAsync(admin, target, null, Grant(AppRoles.Teacher, _scenario.F1));

        stale.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
        stale.Headers.ETag.Should().NotBeNull();
        missing.StatusCode.Should().Be(HttpStatusCode.PreconditionRequired);
        (await ProvisioningSeed.ScalarAsync<long>(_database, "SELECT count(*) FROM genesis.role_assignment WHERE user_id = $1", target)).Should().Be(2);
    }

    [Fact]
    public async Task The_change_is_effective_on_the_targets_next_request()
    {
        var (_, _, admin) = await ActorAsync(AppRoles.Admin);
        var (target, email, _) = await ActorAsync(AppRoles.Student);
        using var targetClient = _factory.CreateClientFor(target, email);
        (await targetClient.GetFromJsonAsync<MeDto>("/api/v1/me", Ct))!.Roles.Select(r => r.Role).Should().Equal(AppRoles.Student);
        var multiplexer = await ConnectionMultiplexer.ConnectAsync(redis.ConnectionString);
        await using var _ = multiplexer;
        var key = $"genesis:caller:{target:D}";
        (await multiplexer.GetDatabase().KeyExistsAsync(key)).Should().BeTrue();

        var response = await PutRolesAsync(admin, target, await ETagAsync(admin, target), Grant(AppRoles.Teacher, _scenario.F1));

        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        (await multiplexer.GetDatabase().KeyExistsAsync(key)).Should().BeFalse();
        (await targetClient.GetFromJsonAsync<MeDto>("/api/v1/me", Ct))!.Roles.Select(r => r.Role).Should().Equal(AppRoles.Teacher);
    }

    [Fact]
    public async Task Nobody_changes_their_own_roles()
    {
        var (admin, _, client) = await ActorAsync(AppRoles.Admin);
        var tag = await ETagAsync(client, admin);

        var response = await PutRolesAsync(client, admin, tag, Grant(AppRoles.Admin), Grant(AppRoles.Teacher, _scenario.F1));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await CodeAsync(response)).Should().Be("identity.user.role_not_assignable");
        (await ProvisioningSeed.ScalarAsync<long>(_database, "SELECT count(*) FROM genesis.role_assignment WHERE user_id = $1", admin)).Should().Be(1);
    }

    [Fact]
    public async Task The_general_secretariat_cannot_grant_or_take_away_the_elevated_roles_but_manages_the_rest()
    {
        var (_, _, sg) = await ActorAsync(AppRoles.GeneralSecretariat);
        var (_, _, admin) = await ActorAsync(AppRoles.Admin);
        var (teacher, _, _) = await ActorAsync(AppRoles.Teacher, _scenario.F1);
        var (otherAdmin, _, _) = await ActorAsync(AppRoles.Admin);

        var grant = await PutRolesAsync(sg, teacher, await ETagAsync(sg, teacher), Grant(AppRoles.Teacher, _scenario.F1), Grant(AppRoles.Admin));
        grant.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await CodeAsync(grant)).Should().Be("identity.user.role_not_assignable");

        var strip = await PutRolesAsync(sg, otherAdmin, await ETagAsync(sg, otherAdmin), Grant(AppRoles.Teacher, _scenario.F1));
        strip.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await CodeAsync(strip)).Should().Be("identity.user.role_not_assignable");

        var ok = await PutRolesAsync(sg, teacher, await ETagAsync(sg, teacher), Grant(AppRoles.Teacher, _scenario.F1), Grant(AppRoles.DeanOffice, _scenario.F1));
        ok.StatusCode.Should().Be(HttpStatusCode.OK, because: await ok.Content.ReadAsStringAsync(Ct));
        (await ProvisioningSeed.ScalarAsync<long>(_database, "SELECT count(*) FROM genesis.role_assignment WHERE user_id = $1 AND role = 'admin'", otherAdmin)).Should().Be(1);
        admin.Dispose();
    }

    [Fact]
    public async Task The_general_secretariat_cannot_change_the_other_roles_of_an_administrator_or_of_a_peer()
    {
        var (_, _, sg) = await ActorAsync(AppRoles.GeneralSecretariat);
        var (admin, _, _) = await ActorAsync(AppRoles.Admin);
        await IdentitySeed.RoleAsync(_database, admin, AppRoles.Teacher, _scenario.F1);
        var (peer, _, _) = await ActorAsync(AppRoles.GeneralSecretariat);

        // The elevated grant is left as it is; only the ordinary roles around it would change.
        var addStudent = await PutRolesAsync(sg, admin, await ETagAsync(sg, admin), Grant(AppRoles.Admin), Grant(AppRoles.Teacher, _scenario.F1), Grant(AppRoles.Student));
        var stripTeacher = await PutRolesAsync(sg, admin, await ETagAsync(sg, admin), Grant(AppRoles.Admin));
        var addToPeer = await PutRolesAsync(sg, peer, await ETagAsync(sg, peer), Grant(AppRoles.GeneralSecretariat), Grant(AppRoles.DeanOffice, _scenario.F1));

        foreach (var response in new[] { addStudent, stripTeacher, addToPeer })
        {
            response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await CodeAsync(response)).Should().Be("identity.user.role_not_assignable");
        }

        (await ProvisioningSeed.ScalarAsync<long>(_database, "SELECT count(*) FROM genesis.role_assignment WHERE user_id = $1", admin)).Should().Be(2);
        (await ProvisioningSeed.ScalarAsync<long>(_database, "SELECT count(*) FROM genesis.role_assignment WHERE user_id = $1", peer)).Should().Be(1);
    }

    [Fact]
    public async Task An_account_on_a_student_domain_never_receives_a_staff_role()
    {
        var (_, _, admin) = await ActorAsync(AppRoles.Admin);
        var (_, _, sg) = await ActorAsync(AppRoles.GeneralSecretariat);
        var student = Guid.CreateVersion7();
        await IdentitySeed.UserAsync(_database, email: $"{student:N}@{ProvisioningSeed.StudentDomain}", id: student);
        await IdentitySeed.RoleAsync(_database, student, AppRoles.Student);

        foreach (var caller in new[] { admin, sg })
        {
            var response = await PutRolesAsync(caller, student, "*", Grant(AppRoles.Student), Grant(AppRoles.FacultySecretariat, _scenario.F1));
            response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await CodeAsync(response)).Should().Be("identity.user.role_not_assignable");
        }

        (await ProvisioningSeed.ScalarAsync<long>(_database, "SELECT count(*) FROM genesis.role_assignment WHERE user_id = $1", student)).Should().Be(1);
    }

    [Fact]
    public async Task Sending_the_same_roles_again_writes_nothing_and_keeps_the_tag()
    {
        var (_, _, admin) = await ActorAsync(AppRoles.Admin);
        var (target, _, _) = await ActorAsync(AppRoles.Teacher, _scenario.F1);
        var tag = await ETagAsync(admin, target);
        var audit = await ProvisioningSeed.ScalarAsync<long>(_database, "SELECT count(*) FROM genesis.audit_event WHERE entity = 'app_user' AND entity_id = $1", target);

        var response = await PutRolesAsync(admin, target, tag, Grant(AppRoles.Teacher, _scenario.F1));

        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        response.Headers.ETag!.ToString().Should().Be(tag);
        (await ProvisioningSeed.ScalarAsync<long>(_database, "SELECT count(*) FROM genesis.audit_event WHERE entity = 'app_user' AND entity_id = $1", target)).Should().Be(audit);
    }

    [Fact]
    public async Task A_faculty_secretariat_a_teacher_and_a_general_secretariat_without_a_second_factor_cannot_manage_users()
    {
        var (_, _, sf) = await ActorAsync(AppRoles.FacultySecretariat, _scenario.F1, "aal1");
        var (_, _, teacher) = await ActorAsync(AppRoles.Teacher, _scenario.F1, "aal1");
        var (_, _, sgAal1) = await ActorAsync(AppRoles.GeneralSecretariat, aal: "aal1");
        var (target, _, _) = await ActorAsync(AppRoles.Student);

        foreach (var client in new[] { sf, teacher })
        {
            (await client.GetAsync("/api/v1/users", Ct)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await client.GetAsync($"/api/v1/users/{target}", Ct)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await PutRolesAsync(client, target, "*", Grant(AppRoles.Teacher, _scenario.F1))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        var mfa = await PutRolesAsync(sgAal1, target, "\"x\"", Grant(AppRoles.Teacher, _scenario.F1));
        mfa.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await CodeAsync(mfa)).Should().Be("auth.mfa_required");
        (await ProvisioningSeed.ScalarAsync<string>(_database, "SELECT role FROM genesis.role_assignment WHERE user_id = $1", target)).Should().Be("student");
    }

    [Fact]
    public async Task Invalid_grants_fail_validation_and_change_nothing()
    {
        var (_, _, admin) = await ActorAsync(AppRoles.Admin);
        var (target, _, _) = await ActorAsync(AppRoles.Teacher, _scenario.F1);
        var tag = await ETagAsync(admin, target);

        foreach (var roles in new[]
                 {
                     Array.Empty<RoleGrantDto>(),
                     [Grant(AppRoles.DeanOffice)],
                     [Grant(AppRoles.Admin, _scenario.F1)],
                     [Grant("wizard")],
                     [Grant(AppRoles.Teacher, Guid.CreateVersion7())],
                     [new RoleGrantDto(AppRoles.Teacher, _scenario.F2, _scenario.Program1)],
                 })
        {
            var response = await PutRolesAsync(admin, target, tag, roles);
            response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity, because: await response.Content.ReadAsStringAsync(Ct));
            (await CodeAsync(response)).Should().Be("validation.failed");
        }

        (await ProvisioningSeed.ScalarAsync<string>(_database, "SELECT role FROM genesis.role_assignment WHERE user_id = $1", target)).Should().Be("teacher");
        (await PutRolesAsync(admin, Guid.CreateVersion7(), "*", Grant(AppRoles.Teacher, _scenario.F1))).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_last_administrator_cannot_lose_the_role_even_when_two_admins_remove_each_other_at_once()
    {
        for (var round = 0; round < 5; round++)
        {
            var (a, _, clientA) = await ActorAsync(AppRoles.Admin);
            var (b, _, clientB) = await ActorAsync(AppRoles.Admin);
            var tagOfB = await ETagAsync(clientA, b);
            var tagOfA = await ETagAsync(clientB, a);

            // Other administrators of earlier rounds would count; deactivate them so each round has exactly two.
            await IdentitySeed.ExecAsync(
                _database,
                "UPDATE genesis.app_user SET status = 'suspended', deactivated_at = NULL WHERE id IN (SELECT user_id FROM genesis.role_assignment WHERE role = 'admin') AND id NOT IN ($1, $2)",
                a,
                b);

            var results = await Task.WhenAll(
                PutRolesAsync(clientA, b, tagOfB, Grant(AppRoles.Teacher, _scenario.F1)),
                PutRolesAsync(clientB, a, tagOfA, Grant(AppRoles.Teacher, _scenario.F1)));

            results.Select(r => r.StatusCode).Order().Should().Equal(HttpStatusCode.OK, HttpStatusCode.Conflict);
            var refused = results.Single(r => r.StatusCode == HttpStatusCode.Conflict);
            (await CodeAsync(refused)).Should().Be("identity.user.last_admin");
            (await ProvisioningSeed.ScalarAsync<long>(
                _database,
                "SELECT count(*) FROM genesis.role_assignment r JOIN genesis.app_user u ON u.id = r.user_id WHERE r.role = 'admin' AND u.status = 'active' AND u.id IN ($1, $2)",
                a,
                b)).Should().Be(1);
        }
    }

    [Fact]
    public async Task Users_list_by_cursor_and_filter_by_role_faculty_status_and_text()
    {
        var (_, _, admin) = await ActorAsync(AppRoles.Admin);
        for (var i = 0; i < 5; i++)
        {
            var id = Guid.CreateVersion7();
            await IdentitySeed.UserAsync(_database, email: $"lister{i}@ura.example", id: id);
            await IdentitySeed.RoleAsync(_database, id, AppRoles.Teacher, i < 3 ? _scenario.F1 : _scenario.F2);
        }

        var all = new List<UserDto>();
        string? cursor = null;
        var pages = 0;
        do
        {
            var url = "/api/v1/users?role=teacher&limit=2" + (cursor is null ? string.Empty : "&cursor=" + Uri.EscapeDataString(cursor));
            var page = (await admin.GetFromJsonAsync<Page<UserDto>>(url, Ct))!;
            all.AddRange(page.Items);
            cursor = page.NextCursor;
            pages++;
        }
        while (cursor is not null && pages < 10);

        pages.Should().Be(3);
        all.Should().HaveCount(5).And.OnlyContain(u => u.Roles.Any(r => r.Role == "teacher"));
        all.Select(u => u.Id).Should().OnlyHaveUniqueItems();
        all.Select(u => u.CreatedAt).Should().BeInDescendingOrder();
        (await admin.GetFromJsonAsync<Page<UserDto>>($"/api/v1/users?role=teacher&faculty={_scenario.F1}", Ct))!.Items.Should().HaveCount(3);
        (await admin.GetFromJsonAsync<Page<UserDto>>("/api/v1/users?q=LISTER4", Ct))!.Items.Should().ContainSingle().Which.Email.Should().Be("lister4@ura.example");
        (await admin.GetFromJsonAsync<Page<UserDto>>("/api/v1/users?q=%25", Ct))!.Items.Should().BeEmpty();
        (await admin.GetFromJsonAsync<Page<UserDto>>("/api/v1/users?status=suspended", Ct))!.Items.Should().BeEmpty();
        (await admin.GetAsync("/api/v1/users?status=bogus", Ct)).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await admin.GetAsync("/api/v1/users?limit=201", Ct)).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await admin.GetAsync($"/api/v1/users/{Guid.CreateVersion7()}", Ct)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public void The_role_replacement_and_the_invitation_use_the_auth_sensitive_rate_limit()
    {
        var endpoints = _factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToList();

        foreach (var name in new[] { "replaceUserRoles", "inviteUsers" })
        {
            var endpoint = endpoints.Single(e => e.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName == name);
            endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>()!.PolicyName.Should().Be(RateLimitSetup.AuthSensitive);
        }
    }
}
