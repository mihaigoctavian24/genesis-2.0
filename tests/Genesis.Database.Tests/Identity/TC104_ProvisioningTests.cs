using System.Net;
using System.Net.Http.Headers;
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
/// TC-104 c/d/e and SRS-IAM-01/02/03: the first authenticated request of a subject creates the account the institution's
/// rules allow (a student by domain, staff only through a pending invitation), in one transaction with the teacher link and
/// the conversion of pending group links, and refuses everyone else without writing anything.
/// </summary>
public sealed class TC104_ProvisioningTests(PostgresFixture postgres) : IAsyncLifetime
{
    private TestDatabase _database = null!;
    private Scenario _scenario = null!;
    private IdentityApiFactory _factory = null!;
    private Guid _inviter;
    private long _baselineUsers;
    private long _baselineRoles;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _database = await postgres.CloneAsync(nameof(TC104_ProvisioningTests));
        _scenario = await ScenarioBuilder.BuildAsync(_database);
        await ProvisioningSeed.InstitutionAsync(_database);
        _inviter = await IdentitySeed.UserAsync(_database, email: "inviter@ura.example");
        await IdentitySeed.RoleAsync(_database, _inviter, AppRoles.Admin);
        _baselineUsers = await CountAsync("app_user");
        _baselineRoles = await CountAsync("role_assignment");
        _factory = new IdentityApiFactory(_database);
    }

    public async ValueTask DisposeAsync()
    {
        _factory.Dispose();
        await _database.DisposeAsync();
    }

    private Task<long> CountAsync(string table) =>
        ProvisioningSeed.ScalarAsync<long>(_database, $"SELECT count(*) FROM genesis.{table}");

    private async Task<HttpResponseMessage> GetMeAsync(Guid sub, string email, bool? emailVerified = true, bool withMetadata = true)
    {
        var claims = SupabaseClaims.For(email).ToDictionary(c => c.Key, c => c.Value);
        if (!withMetadata)
        {
            claims.Remove("user_metadata");
        }
        else
        {
            claims["user_metadata"] = new Dictionary<string, object> { ["email_verified"] = emailVerified ?? true };
        }

        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _factory.Issuer.CreateToken(sub.ToString(), extraClaims: claims));
        return await client.GetAsync("/api/v1/me", Ct);
    }

    [Fact]
    public async Task TC_104_c_an_invited_teacher_is_provisioned_with_the_grants_the_teacher_link_and_the_audit_trail()
    {
        var sub = Guid.CreateVersion7();
        var teacher = await ProvisioningSeed.TeacherAsync(_database, "prof@ura.example", _scenario.F1);
        var invitation = await ProvisioningSeed.InvitationAsync(
            _database, "prof@ura.example", $$"""[{"role":"teacher","facultyId":"{{_scenario.F1}}"}]""", _inviter);

        var response = await GetMeAsync(sub, "Prof@ura.example");

        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        var me = await response.Content.ReadFromJsonAsync<MeDto>(Ct);
        me!.Id.Should().Be(sub);
        me.Email.Should().Be("prof@ura.example");
        me.DisplayName.Should().Be("prof");
        me.TeacherId.Should().Be(teacher, because: "the link made in the provisioning transaction is already visible on the first request");
        me.Roles.Should().ContainSingle().Which.Should().Be(new RoleGrantDto("teacher", _scenario.F1, null));

        (await ProvisioningSeed.ScalarAsync<Guid>(_database, "SELECT invitation_id FROM genesis.app_user WHERE id = $1", sub)).Should().Be(invitation);
        (await ProvisioningSeed.ScalarAsync<Guid?>(_database, "SELECT granted_by FROM genesis.role_assignment WHERE user_id = $1", sub)).Should().Be(_inviter);
        (await ProvisioningSeed.ScalarAsync<string>(_database, "SELECT status FROM genesis.user_invitation WHERE id = $1", invitation)).Should().Be("accepted");
        (await ProvisioningSeed.ScalarAsync<Guid?>(_database, "SELECT accepted_user_id FROM genesis.user_invitation WHERE id = $1", invitation)).Should().Be(sub);
        (await ProvisioningSeed.ScalarAsync<Guid?>(_database, "SELECT user_id FROM genesis.teacher WHERE id = $1", teacher)).Should().Be(sub);
        (await ProvisioningSeed.ScalarAsync<long>(
            _database,
            "SELECT count(*) FROM genesis.audit_event WHERE context = 'system_job' AND context_ref = $1 AND entity IN ('app_user', 'role_assignment', 'user_invitation', 'teacher')",
            sub)).Should().BeGreaterThanOrEqualTo(4);
    }

    [Fact]
    public async Task An_invited_general_secretariat_without_a_teacher_record_has_no_teacher_id_and_a_later_link_shows_up()
    {
        var sub = Guid.CreateVersion7();
        await ProvisioningSeed.InvitationAsync(_database, "sg@ura.example", """[{"role":"general_secretariat"}]""", _inviter);

        var first = await (await GetMeAsync(sub, "sg@ura.example")).Content.ReadFromJsonAsync<MeDto>(Ct);
        first!.TeacherId.Should().BeNull();
        first.Mfa.Should().Be(new MfaDto(true, "aal1"));

        var teacher = await ProvisioningSeed.TeacherAsync(_database, "other@ura.example", _scenario.F1);
        await IdentitySeed.ExecAsync(_database, "UPDATE genesis.teacher SET user_id = $1 WHERE id = $2", sub, teacher);
        // The host runs without Redis, so the next request reads the database.
        var later = await (await GetMeAsync(sub, "sg@ura.example")).Content.ReadFromJsonAsync<MeDto>(Ct);
        later!.TeacherId.Should().Be(teacher);
    }

    [Fact]
    public async Task TC_104_d_a_student_is_provisioned_with_the_student_role_the_pending_groups_and_the_local_part_as_name()
    {
        var sub = Guid.CreateVersion7();
        var second = await NewLeafGroupAsync();
        await ProvisioningSeed.PendingAsync(_database, "ana@stud.ura.example", _scenario.LeafGroup);
        await ProvisioningSeed.PendingAsync(_database, "ana@stud.ura.example", second);
        await ProvisioningSeed.PendingAsync(_database, "other@stud.ura.example", _scenario.LeafGroup);

        var response = await GetMeAsync(sub, "Ana@stud.ura.example");

        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        var me = await response.Content.ReadFromJsonAsync<MeDto>(Ct);
        me!.DisplayName.Should().Be("ana");
        me.Roles.Should().ContainSingle().Which.Should().Be(new RoleGrantDto("student", null, null));
        me.StudentGroups.Should().BeEquivalentTo([_scenario.LeafGroup, second]);
        me.State.Should().Be("active");
        (await ProvisioningSeed.ScalarAsync<long>(_database, "SELECT count(*) FROM genesis.student_membership WHERE user_id = $1", sub)).Should().Be(2);
        (await ProvisioningSeed.ScalarAsync<long>(_database, "SELECT count(*) FROM genesis.pending_student_membership WHERE email = 'ana@stud.ura.example'")).Should().Be(0);
        (await ProvisioningSeed.ScalarAsync<long>(_database, "SELECT count(*) FROM genesis.pending_student_membership WHERE email = 'other@stud.ura.example'")).Should().Be(1, because: "other addresses keep their links");
    }

    [Fact]
    public async Task A_student_without_pending_links_is_active_without_a_group()
    {
        var sub = Guid.CreateVersion7();

        var me = await (await GetMeAsync(sub, "new@stud.ura.example")).Content.ReadFromJsonAsync<MeDto>(Ct);

        me!.State.Should().Be("student_without_group");
        me.StudentGroups.Should().BeEmpty();
    }

    [Fact]
    public async Task TC_104_e_staff_without_an_invitation_is_refused_and_nothing_is_written()
    {
        var response = await GetMeAsync(Guid.CreateVersion7(), "nobody@ura.example");

        await AssertRefusedAsync(response);
        await AssertNothingWrittenAsync();
    }

    [Fact]
    public async Task An_expired_pending_invitation_counts_as_absent()
    {
        await ProvisioningSeed.InvitationAsync(_database, "late@ura.example", """[{"role":"teacher"}]""", _inviter, expired: true);

        await AssertRefusedAsync(await GetMeAsync(Guid.CreateVersion7(), "late@ura.example"));
        await AssertNothingWrittenAsync();
    }

    [Fact]
    public async Task An_address_outside_the_allowed_domains_is_refused_even_with_an_invitation()
    {
        await ProvisioningSeed.InvitationAsync(_database, "x@elsewhere.example", """[{"role":"teacher"}]""", _inviter);

        await AssertRefusedAsync(await GetMeAsync(Guid.CreateVersion7(), "x@elsewhere.example"));
        await AssertRefusedAsync(await GetMeAsync(Guid.CreateVersion7(), "x@sub.stud.ura.example"));
        await AssertNothingWrittenAsync();
    }

    [Fact]
    public async Task A_token_whose_metadata_says_the_address_is_unverified_is_refused()
    {
        await AssertRefusedAsync(await GetMeAsync(Guid.CreateVersion7(), "unverified@stud.ura.example", emailVerified: false));
        await AssertNothingWrittenAsync();
    }

    [Fact]
    public async Task A_token_without_user_metadata_is_provisioned()
    {
        var response = await GetMeAsync(Guid.CreateVersion7(), "plain@stud.ura.example", withMetadata: false);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task An_init_style_grant_without_a_faculty_produces_an_admin_role()
    {
        var sub = Guid.CreateVersion7();
        await ProvisioningSeed.InvitationAsync(_database, "root@ura.example", """[{"role":"admin"}]""", invitedBy: null);

        var me = await (await GetMeAsync(sub, "root@ura.example")).Content.ReadFromJsonAsync<MeDto>(Ct);

        me!.Roles.Should().ContainSingle().Which.Role.Should().Be("admin");
        (await ProvisioningSeed.ScalarAsync<Guid?>(_database, "SELECT granted_by FROM genesis.role_assignment WHERE user_id = $1", sub)).Should().BeNull();
    }

    [Fact]
    public async Task A_participant_that_throws_leaves_nothing_provisioned()
    {
        var sub = Guid.CreateVersion7();
        var invitation = await ProvisioningSeed.InvitationAsync(_database, "boom@ura.example", """[{"role":"teacher"}]""", _inviter);
        using var failing = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<IUserProvisioningParticipant, ThrowingParticipant>()));
        using var client = failing.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            _factory.Issuer.CreateToken(sub.ToString(), extraClaims: SupabaseClaims.For("boom@ura.example")));

        var response = await client.GetAsync("/api/v1/me", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        (await ProvisioningSeed.ScalarAsync<long>(_database, "SELECT count(*) FROM genesis.app_user WHERE id = $1", sub)).Should().Be(0);
        (await ProvisioningSeed.ScalarAsync<long>(_database, "SELECT count(*) FROM genesis.role_assignment WHERE user_id = $1", sub)).Should().Be(0);
        (await ProvisioningSeed.ScalarAsync<string>(_database, "SELECT status FROM genesis.user_invitation WHERE id = $1", invitation)).Should().Be("pending");
    }

    [Theory]
    [InlineData("suspended")]
    [InlineData("deactivated")]
    public async Task An_invitation_from_an_inviter_who_is_no_longer_active_grants_nothing(string status)
    {
        var inviter = await IdentitySeed.UserAsync(_database, status, email: $"{status}-inviter@ura.example");
        await IdentitySeed.RoleAsync(_database, inviter, AppRoles.Admin);
        var invitation = await ProvisioningSeed.InvitationAsync(_database, $"{status}-invited@ura.example", """[{"role":"general_secretariat"}]""", inviter);

        await AssertRefusedAsync(await GetMeAsync(Guid.CreateVersion7(), $"{status}-invited@ura.example"));

        (await ProvisioningSeed.ScalarAsync<string>(_database, "SELECT status FROM genesis.user_invitation WHERE id = $1", invitation)).Should().Be("pending");
        (await ProvisioningSeed.ScalarAsync<long>(_database, "SELECT count(*) FROM genesis.app_user WHERE email = $1", $"{status}-invited@ura.example")).Should().Be(0);
    }

    [Fact]
    public async Task A_grant_the_inviter_may_no_longer_give_is_dropped_and_the_rest_is_honoured()
    {
        // The faculty secretary of F1 invited a teacher of F1 and of F2, then lost F2 (or never had it).
        var secretary = await IdentitySeed.UserAsync(_database, email: "sf1@ura.example");
        await IdentitySeed.RoleAsync(_database, secretary, AppRoles.FacultySecretariat, _scenario.F1);
        var sub = Guid.CreateVersion7();
        await ProvisioningSeed.InvitationAsync(
            _database,
            "two-faculties@ura.example",
            $$"""[{"role":"teacher","facultyId":"{{_scenario.F1}}"},{"role":"teacher","facultyId":"{{_scenario.F2}}"}]""",
            secretary);

        var response = await GetMeAsync(sub, "two-faculties@ura.example");

        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        (await response.Content.ReadFromJsonAsync<MeDto>(Ct))!.Roles.Should().ContainSingle().Which.Should().Be(new RoleGrantDto("teacher", _scenario.F1, null));
    }

    [Fact]
    public async Task A_grant_whose_faculty_no_longer_exists_is_dropped_instead_of_failing_every_request()
    {
        var invitation = await ProvisioningSeed.InvitationAsync(
            _database, "gone-faculty@ura.example", $$"""[{"role":"dean_office","facultyId":"{{Guid.CreateVersion7()}}"}]""", _inviter);

        await AssertRefusedAsync(await GetMeAsync(Guid.CreateVersion7(), "gone-faculty@ura.example"));
        await AssertNothingWrittenAsync();
        (await ProvisioningSeed.ScalarAsync<string>(_database, "SELECT status FROM genesis.user_invitation WHERE id = $1", invitation)).Should().Be("pending");
    }

    [Fact]
    public async Task A_database_refusal_during_provisioning_is_the_documented_403_not_a_500()
    {
        var sub = Guid.CreateVersion7();
        await ProvisioningSeed.InvitationAsync(_database, "refused@ura.example", """[{"role":"teacher"}]""", _inviter);
        using var refusing = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<IUserProvisioningParticipant, ForeignKeyViolatingParticipant>()));
        using var client = refusing.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            _factory.Issuer.CreateToken(sub.ToString(), extraClaims: SupabaseClaims.For("refused@ura.example")));

        await AssertRefusedAsync(await client.GetAsync("/api/v1/me", Ct));
        (await ProvisioningSeed.ScalarAsync<long>(_database, "SELECT count(*) FROM genesis.app_user WHERE id = $1", sub)).Should().Be(0);
    }

    private static async Task AssertRefusedAsync(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden, because: await response.Content.ReadAsStringAsync(Ct));
        (await response.Content.ReadFromJsonAsync<GenesisProblem>(Ct))!.Code.Should().Be("identity.not_provisioned");
    }

    private async Task AssertNothingWrittenAsync()
    {
        (await CountAsync("app_user")).Should().Be(_baselineUsers);
        (await CountAsync("role_assignment")).Should().Be(_baselineRoles);
        (await ProvisioningSeed.ScalarAsync<long>(_database, "SELECT count(*) FROM genesis.user_invitation WHERE status <> 'pending'")).Should().Be(0);
    }

    private async Task<Guid> NewLeafGroupAsync()
    {
        var id = Guid.CreateVersion7();
        await IdentitySeed.ExecAsync(
            _database,
            "INSERT INTO genesis.student_group (id, program_id, academic_year_id, parent_id, kind, study_year, code, label) " +
            "SELECT $1, $2, academic_year_id, $3, 'group', 1, 'G2', 'G2' FROM genesis.student_group WHERE id = $3",
            id,
            _scenario.Program1,
            _scenario.YearGroup);
        return id;
    }

    // Links the new account to a group that does not exist: the foreign key refuses the provisioning transaction.
    private sealed class ForeignKeyViolatingParticipant : IUserProvisioningParticipant
    {
        public async Task OnUserProvisionedAsync(IUnitOfWorkScope scope, ProvisionedUser user, CancellationToken ct)
        {
            await using var command = new Npgsql.NpgsqlCommand(
                "INSERT INTO genesis.student_membership (user_id, student_group_id) VALUES ($1, $2)", scope.Connection, scope.Transaction);
            command.Parameters.Add(new Npgsql.NpgsqlParameter { Value = user.UserId });
            command.Parameters.Add(new Npgsql.NpgsqlParameter { Value = Guid.CreateVersion7() });
            await command.ExecuteNonQueryAsync(ct);
        }
    }

    private sealed class ThrowingParticipant : IUserProvisioningParticipant
    {
        public Task OnUserProvisionedAsync(IUnitOfWorkScope scope, ProvisionedUser user, CancellationToken ct) =>
            throw new InvalidOperationException("participant failure");
    }
}
