using System.Net;
using Genesis.Api.Infrastructure.Auth;
using Genesis.Contracts;
using Genesis.Contracts.Errors;
using Genesis.Contracts.Identity;
using Genesis.Database.Tests.Identity.Infrastructure;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Identity;

/// <summary>
/// SRS-IAM-02, D-13 and TH-43: staff invitations in bulk, who may invite whom (P12.8), the institution's domain rule,
/// the expiry of old invitations and the invitations a faculty secretariat can see.
/// </summary>
public sealed class SRS_IAM_02_InvitationTests(PostgresFixture postgres) : IAsyncLifetime
{
    private TestDatabase _database = null!;
    private Scenario _scenario = null!;
    private IdentityApiFactory _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _database = await postgres.CloneAsync(nameof(SRS_IAM_02_InvitationTests));
        _scenario = await ScenarioBuilder.BuildAsync(_database);
        await ProvisioningSeed.InstitutionAsync(_database);
        _factory = new IdentityApiFactory(_database);
    }

    public async ValueTask DisposeAsync()
    {
        _factory.Dispose();
        await _database.DisposeAsync();
    }

    private async Task<(Guid Id, HttpClient Client)> ActorAsync(string role, Guid? faculty = null, string aal = "aal2")
    {
        var id = Guid.CreateVersion7();
        var email = $"{id:N}@ura.example";
        await IdentitySeed.UserAsync(_database, email: email, id: id);
        await IdentitySeed.RoleAsync(_database, id, role, faculty);
        return (id, _factory.CreateClientFor(id, email, aal));
    }

    private static InvitationRequest Request(params InvitationRow[] rows) => new(rows);

    private static async Task<InvitationResultDto> ResultAsync(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.Accepted, because: await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<InvitationResultDto>(Ct))!;
    }

    private Task<long> CountAsync(string sql, params object?[] args) =>
        ProvisioningSeed.ScalarAsync<long>(_database, sql, args);

    [Fact]
    public async Task A_general_secretariat_invites_three_people_in_one_request_without_sending_any_email()
    {
        var (sg, client) = await ActorAsync(AppRoles.GeneralSecretariat);

        var response = await client.PostAsJsonAsync(
            "/api/v1/users/invitations",
            Request(
                new InvitationRow("t1@ura.example", AppRoles.Teacher, _scenario.F1),
                new InvitationRow("sf2@ura.example", AppRoles.FacultySecretariat, _scenario.F2),
                new InvitationRow("dean1@ura.example", AppRoles.DeanOffice, _scenario.F1)),
            Ct);

        var result = await ResultAsync(response);
        result.SignInUrl.Should().Be("http://localhost:3000/ro/login");
        result.Rows.Should().HaveCount(3).And.OnlyContain(r => r.Outcome == "created" && r.InvitationId != null && r.Code == null);
        result.Rows.Select(r => r.Index).Should().Equal(0, 1, 2);
        (await CountAsync("SELECT count(*) FROM genesis.user_invitation WHERE status = 'pending' AND invited_by = $1 AND email_outbox_id IS NULL", sg)).Should().Be(3);
        (await CountAsync("SELECT count(*) FROM genesis.email_outbox")).Should().Be(0);
        (await CountAsync("SELECT count(*) FROM genesis.audit_event WHERE entity = 'user_invitation' AND actor_id = $1", sg)).Should().BeGreaterThanOrEqualTo(3);
        (await ProvisioningSeed.ScalarAsync<string>(_database, "SELECT grants::text FROM genesis.user_invitation WHERE email = 'sf2@ura.example'"))
            .Should().Contain(_scenario.F2.ToString());
    }

    [Fact]
    public async Task The_assignability_table_decides_each_row_and_a_refused_row_does_not_fail_the_others()
    {
        var (_, sg) = await ActorAsync(AppRoles.GeneralSecretariat);
        var (_, sf) = await ActorAsync(AppRoles.FacultySecretariat, _scenario.F1, "aal1");

        var asSg = await ResultAsync(await sg.PostAsJsonAsync(
            "/api/v1/users/invitations",
            Request(
                new InvitationRow("admin2@ura.example", AppRoles.Admin),
                new InvitationRow("sg2@ura.example", AppRoles.GeneralSecretariat),
                new InvitationRow("ok1@ura.example", AppRoles.Teacher, _scenario.F1)),
            Ct));
        asSg.Rows.Select(r => (r.Outcome, r.Code)).Should().Equal(
            ("refused", "identity.user.role_not_assignable"),
            ("refused", "identity.user.role_not_assignable"),
            ("created", null));

        var asSf = await ResultAsync(await sf.PostAsJsonAsync(
            "/api/v1/users/invitations",
            Request(
                new InvitationRow("other-faculty@ura.example", AppRoles.Teacher, _scenario.F2),
                new InvitationRow("no-faculty@ura.example", AppRoles.Teacher),
                new InvitationRow("sf-peer@ura.example", AppRoles.FacultySecretariat, _scenario.F1),
                new InvitationRow("own@ura.example", AppRoles.Teacher, _scenario.F1)),
            Ct));
        asSf.Rows.Select(r => (r.Outcome, r.Code)).Should().Equal(
            ("refused", "identity.user.role_not_assignable"),
            ("refused", "identity.user.role_not_assignable"),
            ("refused", "identity.user.role_not_assignable"),
            ("created", null));
        (await CountAsync("SELECT count(*) FROM genesis.user_invitation WHERE email IN ('admin2@ura.example', 'sg2@ura.example', 'other-faculty@ura.example', 'no-faculty@ura.example', 'sf-peer@ura.example')"))
            .Should().Be(0);
    }

    [Fact]
    public async Task An_administrator_may_invite_any_role()
    {
        var (_, admin) = await ActorAsync(AppRoles.Admin);

        var result = await ResultAsync(await admin.PostAsJsonAsync(
            "/api/v1/users/invitations",
            Request(
                new InvitationRow("admin3@ura.example", AppRoles.Admin),
                new InvitationRow("sg3@ura.example", AppRoles.GeneralSecretariat)),
            Ct));

        result.Rows.Should().OnlyContain(r => r.Outcome == "created");
    }

    [Theory]
    [InlineData("ana@stud.ura.example")]
    [InlineData("x@outside.invalid")]
    [InlineData("someone@ura.example.evil.test")]
    public async Task A_student_or_outside_domain_is_refused(string email)
    {
        var (_, sg) = await ActorAsync(AppRoles.GeneralSecretariat);

        var result = await ResultAsync(await sg.PostAsJsonAsync("/api/v1/users/invitations", Request(new InvitationRow(email, AppRoles.Teacher, _scenario.F1)), Ct));

        result.Rows.Should().ContainSingle().Which.Should().Match<InvitationRowResult>(r => r.Outcome == "refused" && r.Code == "identity.invitation.domain_not_allowed");
    }

    [Fact]
    public async Task A_malformed_address_or_scope_is_refused_as_a_validation_failure()
    {
        var (_, sg) = await ActorAsync(AppRoles.GeneralSecretariat);

        var result = await ResultAsync(await sg.PostAsJsonAsync(
            "/api/v1/users/invitations",
            Request(
                new InvitationRow("not-an-address", AppRoles.Teacher, _scenario.F1),
                new InvitationRow("dean-without-faculty@ura.example", AppRoles.DeanOffice),
                new InvitationRow("unknown-faculty@ura.example", AppRoles.Teacher, Guid.CreateVersion7()),
                new InvitationRow("program-elsewhere@ura.example", AppRoles.Teacher, _scenario.F2, _scenario.Program1),
                new InvitationRow("bad-role@ura.example", "wizard", _scenario.F1),
                new InvitationRow("two@ats@ura.example", AppRoles.Teacher, _scenario.F1),
                new InvitationRow("@ura.example", AppRoles.Teacher, _scenario.F1),
                new InvitationRow("ctl\u0001char@ura.example", AppRoles.Teacher, _scenario.F1)),
            Ct));

        result.Rows.Should().HaveCount(8).And.OnlyContain(r => r.Outcome == "refused" && r.Code == "validation.failed");
    }

    [Fact]
    public async Task An_address_with_a_pending_invitation_or_an_account_is_reported_and_not_invited_again()
    {
        var (sg, client) = await ActorAsync(AppRoles.GeneralSecretariat);
        await ProvisioningSeed.InvitationAsync(_database, "pending@ura.example", """[{"role":"teacher","facultyId":null}]""", sg);
        await IdentitySeed.UserAsync(_database, email: "member@ura.example");

        var result = await ResultAsync(await client.PostAsJsonAsync(
            "/api/v1/users/invitations",
            Request(
                new InvitationRow("pending@ura.example", AppRoles.Teacher, _scenario.F1),
                new InvitationRow("member@ura.example", AppRoles.Teacher, _scenario.F1),
                new InvitationRow("fresh@ura.example", AppRoles.Teacher, _scenario.F1),
                new InvitationRow("FRESH@ura.example", AppRoles.Teacher, _scenario.F1)),
            Ct));

        result.Rows.Select(r => r.Outcome).Should().Equal("already_invited", "already_user", "created", "already_invited");
        (await CountAsync("SELECT count(*) FROM genesis.user_invitation WHERE email = 'pending@ura.example'")).Should().Be(1);
        (await CountAsync("SELECT count(*) FROM genesis.user_invitation WHERE email = 'fresh@ura.example'")).Should().Be(1);
    }

    [Fact]
    public async Task A_faculty_secretariat_learns_about_existing_accounts_and_invitations_only_within_its_own_reach()
    {
        var (sf1Id, sf1) = await ActorAsync(AppRoles.FacultySecretariat, _scenario.F1, "aal1");
        var (sgId, _) = await ActorAsync(AppRoles.GeneralSecretariat);
        var colleague = await IdentitySeed.UserAsync(_database, email: "colleague@ura.example");
        await IdentitySeed.RoleAsync(_database, colleague, AppRoles.Teacher, _scenario.F1);
        var elsewhere = await IdentitySeed.UserAsync(_database, email: "rector@ura.example");
        await IdentitySeed.RoleAsync(_database, elsewhere, AppRoles.Admin);
        await ProvisioningSeed.InvitationAsync(_database, "mine@ura.example", $$"""[{"role":"teacher","facultyId":"{{_scenario.F1}}"}]""", sf1Id);
        await ProvisioningSeed.InvitationAsync(_database, "theirs@ura.example", """[{"role":"general_secretariat"}]""", sgId);

        var result = await ResultAsync(await sf1.PostAsJsonAsync(
            "/api/v1/users/invitations",
            Request(
                new InvitationRow("colleague@ura.example", AppRoles.Teacher, _scenario.F1),
                new InvitationRow("rector@ura.example", AppRoles.Teacher, _scenario.F1),
                new InvitationRow("mine@ura.example", AppRoles.Teacher, _scenario.F1),
                new InvitationRow("theirs@ura.example", AppRoles.Teacher, _scenario.F1)),
            Ct));

        result.Rows.Select(r => r.Outcome).Should().Equal("already_user", "not_created", "already_invited", "not_created");
        result.Rows.Should().OnlyContain(r => r.InvitationId == null && r.Code == null);
    }

    [Fact]
    public async Task An_invitation_that_ran_out_is_closed_and_does_not_block_a_new_one()
    {
        var (_, client) = await ActorAsync(AppRoles.GeneralSecretariat);
        var old = await ProvisioningSeed.InvitationAsync(_database, "late@ura.example", """[{"role":"teacher"}]""", null, expired: true);

        var result = await ResultAsync(await client.PostAsJsonAsync("/api/v1/users/invitations", Request(new InvitationRow("late@ura.example", AppRoles.Teacher, _scenario.F1)), Ct));

        result.Rows.Should().ContainSingle().Which.Outcome.Should().Be("created");
        (await ProvisioningSeed.ScalarAsync<string>(_database, "SELECT status FROM genesis.user_invitation WHERE id = $1", old)).Should().Be("expired");
        (await CountAsync("SELECT count(*) FROM genesis.user_invitation WHERE email = 'late@ura.example' AND status = 'pending'")).Should().Be(1);
    }

    [Fact]
    public async Task The_address_is_stored_trimmed_and_lower_case_and_the_invitation_lasts_fourteen_days()
    {
        var (_, client) = await ActorAsync(AppRoles.GeneralSecretariat);

        var result = await ResultAsync(await client.PostAsJsonAsync("/api/v1/users/invitations", Request(new InvitationRow("  Ana.Pop@URA.example ", AppRoles.Teacher, _scenario.F1)), Ct));

        result.Rows.Should().ContainSingle().Which.Email.Should().Be("ana.pop@ura.example");
        (await ProvisioningSeed.ScalarAsync<DateTime>(_database, "SELECT expires_at FROM genesis.user_invitation WHERE email = 'ana.pop@ura.example'"))
            .Should().Be(ProvisioningSeed.Now.AddDays(14).UtcDateTime);
    }

    [Fact]
    public async Task The_sign_in_address_comes_from_the_web_base_url_setting()
    {
        using var configured = new IdentityApiFactory(_database) { WebBaseUrl = "https://app.ura.example/" };
        var id = Guid.CreateVersion7();
        await IdentitySeed.UserAsync(_database, email: $"{id:N}@ura.example", id: id);
        await IdentitySeed.RoleAsync(_database, id, AppRoles.GeneralSecretariat);

        var result = await ResultAsync(await configured.CreateClientFor(id, $"{id:N}@ura.example", "aal2").PostAsJsonAsync(
            "/api/v1/users/invitations",
            Request(new InvitationRow("cfg@ura.example", AppRoles.Teacher, _scenario.F1)),
            Ct));

        result.SignInUrl.Should().Be("https://app.ura.example/ro/login");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(501)]
    public async Task Zero_or_more_than_five_hundred_rows_fail_validation(int count)
    {
        var (_, client) = await ActorAsync(AppRoles.GeneralSecretariat);
        var rows = Enumerable.Range(0, count).Select(i => new InvitationRow($"bulk{i}@ura.example", AppRoles.Teacher, _scenario.F1)).ToArray();

        var response = await client.PostAsJsonAsync("/api/v1/users/invitations", new InvitationRequest(rows), Ct);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await response.Content.ReadFromJsonAsync<GenesisProblem>(Ct))!.Code.Should().Be("validation.failed");
        (await CountAsync("SELECT count(*) FROM genesis.user_invitation WHERE email LIKE 'bulk%'")).Should().Be(0);
    }

    [Fact]
    public async Task Five_hundred_rows_are_accepted_in_one_transaction()
    {
        var (_, client) = await ActorAsync(AppRoles.GeneralSecretariat);
        var rows = Enumerable.Range(0, 500).Select(i => new InvitationRow($"bulk{i}@ura.example", AppRoles.Teacher, _scenario.F1)).ToArray();

        var result = await ResultAsync(await client.PostAsJsonAsync("/api/v1/users/invitations", new InvitationRequest(rows), Ct));

        result.Rows.Should().HaveCount(500).And.OnlyContain(r => r.Outcome == "created");
        (await CountAsync("SELECT count(*) FROM genesis.user_invitation WHERE email LIKE 'bulk%'")).Should().Be(500);
    }

    [Fact]
    public async Task A_general_secretariat_without_a_second_factor_and_other_roles_cannot_invite()
    {
        var (_, sgAal1) = await ActorAsync(AppRoles.GeneralSecretariat, aal: "aal1");
        var (_, teacher) = await ActorAsync(AppRoles.Teacher, _scenario.F1, "aal1");
        var (_, dean) = await ActorAsync(AppRoles.DeanOffice, _scenario.F1, "aal1");
        var body = Request(new InvitationRow("x@ura.example", AppRoles.Teacher, _scenario.F1));

        var mfa = await sgAal1.PostAsJsonAsync("/api/v1/users/invitations", body, Ct);
        mfa.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await mfa.Content.ReadFromJsonAsync<GenesisProblem>(Ct))!.Code.Should().Be("auth.mfa_required");

        (await teacher.PostAsJsonAsync("/api/v1/users/invitations", body, Ct)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await dean.PostAsJsonAsync("/api/v1/users/invitations", body, Ct)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await CountAsync("SELECT count(*) FROM genesis.user_invitation WHERE email = 'x@ura.example'")).Should().Be(0);
    }

    [Fact]
    public async Task A_faculty_secretariat_lists_and_revokes_only_its_own_invitations()
    {
        var (sf1Id, sf1) = await ActorAsync(AppRoles.FacultySecretariat, _scenario.F1, "aal1");
        var (_, sf2) = await ActorAsync(AppRoles.FacultySecretariat, _scenario.F2, "aal1");
        var (_, sg) = await ActorAsync(AppRoles.GeneralSecretariat);
        var own = (await ResultAsync(await sf1.PostAsJsonAsync("/api/v1/users/invitations", Request(new InvitationRow("a1@ura.example", AppRoles.Teacher, _scenario.F1)), Ct))).Rows[0].InvitationId!.Value;
        var foreign = (await ResultAsync(await sf2.PostAsJsonAsync("/api/v1/users/invitations", Request(new InvitationRow("b2@ura.example", AppRoles.Teacher, _scenario.F2)), Ct))).Rows[0].InvitationId!.Value;

        var listed = await sf1.GetFromJsonAsync<Page<InvitationDto>>("/api/v1/users/invitations", Ct);
        listed!.Items.Should().ContainSingle().Which.Should().Match<InvitationDto>(i => i.Id == own && i.InvitedBy == sf1Id && i.Status == "pending");
        (await sg.GetFromJsonAsync<Page<InvitationDto>>("/api/v1/users/invitations", Ct))!.Items.Select(i => i.Id).Should().BeEquivalentTo([own, foreign]);

        var undisclosed = await sf1.PostAsync($"/api/v1/users/invitations/{foreign}/revoke", null, Ct);
        undisclosed.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ProvisioningSeed.ScalarAsync<string>(_database, "SELECT status FROM genesis.user_invitation WHERE id = $1", foreign)).Should().Be("pending");

        (await sf1.PostAsync($"/api/v1/users/invitations/{own}/revoke", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ProvisioningSeed.ScalarAsync<string>(_database, "SELECT status FROM genesis.user_invitation WHERE id = $1", own)).Should().Be("revoked");
        (await ProvisioningSeed.ScalarAsync<Guid?>(_database, "SELECT revoked_by FROM genesis.user_invitation WHERE id = $1", own)).Should().Be(sf1Id);
        (await sf1.PostAsync($"/api/v1/users/invitations/{own}/revoke", null, Ct)).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await sg.PostAsync($"/api/v1/users/invitations/{foreign}/revoke", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Theory]
    [InlineData(AppRoles.Admin)]
    [InlineData(AppRoles.GeneralSecretariat)]
    public async Task The_general_secretariat_cannot_revoke_an_invitation_it_could_not_have_sent(string role)
    {
        var (adminId, admin) = await ActorAsync(AppRoles.Admin);
        var (_, sg) = await ActorAsync(AppRoles.GeneralSecretariat);
        var invitation = await ProvisioningSeed.InvitationAsync(_database, $"{Guid.CreateVersion7():N}@ura.example", $$"""[{"role":"{{role}}"}]""", adminId);

        var refused = await sg.PostAsync($"/api/v1/users/invitations/{invitation}/revoke", null, Ct);

        refused.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await refused.Content.ReadFromJsonAsync<GenesisProblem>(Ct))!.Code.Should().Be("identity.user.role_not_assignable");
        (await ProvisioningSeed.ScalarAsync<string>(_database, "SELECT status FROM genesis.user_invitation WHERE id = $1", invitation)).Should().Be("pending");
        (await admin.PostAsync($"/api/v1/users/invitations/{invitation}/revoke", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Invitations_page_by_cursor_in_a_stable_order_and_filter_by_status()
    {
        var (_, sg) = await ActorAsync(AppRoles.GeneralSecretariat);
        var rows = Enumerable.Range(0, 5).Select(i => new InvitationRow($"page{i}@ura.example", AppRoles.Teacher, _scenario.F1)).ToArray();
        var created = (await ResultAsync(await sg.PostAsJsonAsync("/api/v1/users/invitations", new InvitationRequest(rows), Ct))).Rows.Select(r => r.InvitationId!.Value).ToList();
        await ProvisioningSeed.InvitationAsync(_database, "gone@ura.example", """[{"role":"teacher"}]""", null, expired: true);
        (await sg.PostAsync($"/api/v1/users/invitations/{created[0]}/revoke", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var seen = new List<Guid>();
        string? cursor = null;
        var pages = 0;
        do
        {
            var url = "/api/v1/users/invitations?status=pending&limit=2" + (cursor is null ? string.Empty : "&cursor=" + Uri.EscapeDataString(cursor));
            var page = (await sg.GetFromJsonAsync<Page<InvitationDto>>(url, Ct))!;
            seen.AddRange(page.Items.Select(i => i.Id));
            page.HasMore.Should().Be(page.NextCursor is not null);
            cursor = page.NextCursor;
            pages++;
        }
        while (cursor is not null && pages < 10);

        pages.Should().Be(2);
        seen.Should().BeEquivalentTo(created.Skip(1)).And.OnlyHaveUniqueItems();
        (await sg.GetFromJsonAsync<Page<InvitationDto>>("/api/v1/users/invitations?status=expired", Ct))!.Items.Should().ContainSingle().Which.Email.Should().Be("gone@ura.example");
        (await sg.GetFromJsonAsync<Page<InvitationDto>>("/api/v1/users/invitations?status=revoked", Ct))!.Items.Should().ContainSingle().Which.Id.Should().Be(created[0]);
        (await sg.GetAsync("/api/v1/users/invitations?status=bogus", Ct)).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await sg.GetAsync("/api/v1/users/invitations?cursor=not-a-cursor", Ct)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
