using System.Net;
using Genesis.Auth.Tests.Infrastructure;
using Genesis.Contracts.Identity;

namespace Genesis.Auth.Tests;

/// <summary>
/// TC-104 a and f against the real local Auth server: the signed sign-up hook refuses addresses outside the institution,
/// an address is confirmed with the 6-digit code from the mail catcher, nobody can tell which accounts exist, passwords
/// must be strong, and codes are limited per address. Runs only with the local stack (see <see cref="LocalSupabase"/>).
/// </summary>
[Collection(LocalSupabaseAuth.Name)]
[Trait("Category", "SupabaseLocal")]
public sealed class TC104_LocalAuthFlowTests(AuthStackFixture stack)
{
    private const string DomainMessage = "Folosește adresa ta de email a universității";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static void RequireStack() => Assert.SkipUnless(LocalSupabase.Available, LocalSupabase.SkipReason);

    [Fact]
    public async Task TC_104_a_sign_up_outside_the_institution_domains_is_refused_by_the_hook_with_its_message()
    {
        RequireStack();

        var signUp = await stack.Auth.SignUpAsync($"intrus-{stack.Run}@outside.invalid", AuthStackFixture.Password, Ct);
        var code = await stack.Auth.RequestCodeAsync($"intrus2-{stack.Run}@outside.invalid", createUser: true, Ct);

        signUp.Status.Should().Be(HttpStatusCode.BadRequest, because: signUp.Describe());
        (signUp.Text("msg") ?? signUp.Text("message")).Should().Contain(DomainMessage);
        code.Status.Should().Be(HttpStatusCode.BadRequest, because: code.Describe());
        (code.Text("msg") ?? code.Text("message")).Should().Contain(DomainMessage);
    }

    [Fact]
    public async Task TC_104_a_an_address_inside_the_domain_gets_no_session_until_the_code_from_the_e_mail_is_verified()
    {
        RequireStack();
        var email = stack.StudentAddress("nou");
        await stack.Mail.ClearAsync(email, Ct);

        var signUp = await stack.Auth.SignUpAsync(email, AuthStackFixture.Password, Ct);
        var beforeCode = await stack.Auth.PasswordLoginAsync(email, AuthStackFixture.Password, Ct);
        var code = await stack.Mail.WaitForCodeAsync(email, Ct);
        var verified = await stack.Auth.VerifyAsync(email, code, "signup", Ct);

        signUp.Status.Should().Be(HttpStatusCode.OK, because: signUp.Describe());
        signUp.Has("access_token").Should().BeFalse(because: "the address is not confirmed yet");
        code.Should().MatchRegex(@"^\d{6}$");
        beforeCode.Status.Should().Be(HttpStatusCode.BadRequest, because: "an unconfirmed address cannot sign in: " + beforeCode.Describe());
        verified.Status.Should().Be(HttpStatusCode.OK, because: verified.Describe());
        verified.Text("access_token").Should().NotBeNullOrEmpty();

        var account = new TestAccount(email, AuthStackFixture.Password) { AccessToken = verified.Text("access_token")! };
        var me = await stack.Get(account, "/api/v1/me", Ct);
        me.StatusCode.Should().Be(HttpStatusCode.OK, because: await me.Content.ReadAsStringAsync(Ct));
        var body = await me.Content.ReadFromJsonAsync<MeDto>(Ct);
        body!.State.Should().Be("student_without_group");
        body.Email.Should().Be(email);
    }

    [Fact]
    public async Task TC_104_a_signing_up_an_existing_address_again_does_not_reveal_that_it_exists()
    {
        RequireStack();
        var account = await stack.RegisterAsync(stack.StudentAddress("dublura"), Ct);

        var again = await stack.Auth.SignUpAsync(account.Email, AuthStackFixture.Password, Ct);

        again.Status.Should().Be(HttpStatusCode.OK, because: again.Describe());
        again.Describe().Should().NotContain("user_already_exists").And.NotContain("already");
    }

    [Fact]
    public async Task TC_104_a_a_wrong_password_and_an_unknown_address_give_the_same_error()
    {
        RequireStack();
        var account = await stack.RegisterAsync(stack.StudentAddress("parola"), Ct);

        var wrongPassword = await stack.Auth.PasswordLoginAsync(account.Email, "Alta-parola-gresita-1A", Ct);
        var unknown = await stack.Auth.PasswordLoginAsync($"fantoma-{stack.Run}@stud.ura.example", "Alta-parola-gresita-1A", Ct);

        wrongPassword.Status.Should().Be(HttpStatusCode.BadRequest, because: wrongPassword.Describe());
        wrongPassword.Text("error_code").Should().Be("invalid_credentials");
        unknown.Status.Should().Be(wrongPassword.Status);
        unknown.Text("error_code").Should().Be(wrongPassword.Text("error_code"));
        unknown.Text("msg").Should().Be(wrongPassword.Text("msg"));
    }

    [Fact]
    public async Task TC_104_a_a_password_reset_request_answers_the_same_for_unknown_and_outside_addresses()
    {
        RequireStack();

        var unknown = await stack.Auth.RecoverAsync($"fantoma-{stack.Run}@ura.example", Ct);
        var outside = await stack.Auth.RecoverAsync($"strain-{stack.Run}@outside.invalid", Ct);

        unknown.Status.Should().Be(HttpStatusCode.OK, because: unknown.Describe());
        outside.Status.Should().Be(HttpStatusCode.OK, because: outside.Describe());
        unknown.Body.GetRawText().Should().Be("{}");
        outside.Body.GetRawText().Should().Be("{}");
    }

    [Theory]
    [InlineData("Scurta-1Aa", "shorter than 12 characters")]
    [InlineData("fara-nicio-cifra-aici", "no digit")]
    [InlineData("FARA-MICI-1234-AICI", "no lower case letter")]
    [InlineData("fara-majuscule-1234", "no upper case letter")]
    public async Task TC_104_a_a_weak_password_is_refused(string password, string reason)
    {
        RequireStack();

        var signUp = await stack.Auth.SignUpAsync(stack.StudentAddress($"slab{(uint)password.GetHashCode(StringComparison.Ordinal)}"), password, Ct);

        signUp.Status.Should().Be(HttpStatusCode.UnprocessableEntity, because: $"{reason}: {signUp.Describe()}");
        signUp.Text("error_code").Should().Be("weak_password");
    }

    [Fact]
    public async Task TC_104_f_a_second_code_request_for_the_same_address_within_a_minute_is_limited()
    {
        RequireStack();
        var email = stack.StudentAddress("cod");
        await stack.Mail.ClearAsync(email, Ct);

        var first = await stack.Auth.RequestCodeAsync(email, createUser: true, Ct);
        var second = await stack.Auth.RequestCodeAsync(email, createUser: true, Ct);

        first.Status.Should().Be(HttpStatusCode.OK, because: first.Describe());
        second.Status.Should().Be((HttpStatusCode)429, because: second.Describe());
        second.Text("error_code").Should().Be("over_email_send_rate_limit");
    }

    [Fact]
    public async Task TC_104_a_a_password_change_can_be_confirmed_with_the_code_of_a_reauthentication_e_mail()
    {
        RequireStack();
        var account = await stack.RegisterAsync(stack.StudentAddress("reautentificare"), Ct);
        await stack.Mail.ClearAsync(account.Email, Ct);

        // The confirmation e-mail of the sign-up started the one-minute limit of the address.
        GoTrueResponse asked;
        var deadline = DateTimeOffset.UtcNow.AddSeconds(75);
        do
        {
            asked = await stack.Auth.ReauthenticateAsync(account.AccessToken, Ct);
            if (asked.Status == HttpStatusCode.OK)
            {
                break;
            }

            await Task.Delay(TimeSpan.FromSeconds(5), Ct);
        }
        while (DateTimeOffset.UtcNow < deadline);

        asked.Status.Should().Be(HttpStatusCode.OK, because: asked.Describe());
        var text = await stack.Mail.WaitForTextAsync(account.Email, Ct);
        var code = await stack.Mail.WaitForCodeAsync(account.Email, Ct);
        var replacement = "Parola-noua-de-test-2027C";
        var changed = await stack.Auth.UpdatePasswordAsync(account.AccessToken, replacement, code, Ct);

        text.Should().NotContain("http", because: "the e-mail carries a code, never a link");
        changed.Status.Should().Be(HttpStatusCode.OK, because: changed.Describe());
    }

    [Fact]
    public async Task TC_104_a_an_address_change_is_confirmed_with_codes_only_and_then_shuts_the_account_out_of_the_api()
    {
        RequireStack();
        var account = await stack.RegisterAsync(stack.StudentAddress("schimbare"), Ct);
        (await stack.Get(account, "/api/v1/me", Ct)).StatusCode.Should().Be(HttpStatusCode.OK);
        var personal = $"personal-{stack.Run}@outside.invalid";
        await stack.Mail.ClearAsync(personal, Ct);
        await stack.Mail.ClearAsync(account.Email, Ct);

        var change = await stack.Auth.UpdateEmailAsync(account.AccessToken, personal, Ct);

        change.Status.Should().Be(HttpStatusCode.OK, because: change.Describe());
        var toNew = await stack.Mail.WaitForTextAsync(personal, Ct);
        var toCurrent = await stack.Mail.WaitForTextAsync(account.Email, Ct);
        toNew.Should().NotContain("http", because: "the change e-mail carries a code, never a link");
        toCurrent.Should().NotContain("http", because: "the change e-mail carries a code, never a link");

        // Both mailboxes confirm (secure e-mail change); the provider then signs tokens for the new address, which the
        // API refuses, because the account stays bound to the institutional address.
        var fromCurrent = await stack.Auth.VerifyAsync(account.Email, await stack.Mail.WaitForCodeAsync(account.Email, Ct), "email_change", Ct);
        var fromNew = await stack.Auth.VerifyAsync(personal, await stack.Mail.WaitForCodeAsync(personal, Ct), "email_change", Ct);
        fromCurrent.Status.Should().Be(HttpStatusCode.OK, because: fromCurrent.Describe());
        fromNew.Status.Should().Be(HttpStatusCode.OK, because: fromNew.Describe());
        var moved = new TestAccount(personal, AuthStackFixture.Password)
        {
            AccessToken = fromNew.Text("access_token") ?? fromCurrent.Text("access_token")!,
        };
        var refused = await stack.Get(moved, "/api/v1/me", Ct);
        refused.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await AuthStackFixture.ProblemCodeAsync(refused, Ct)).Should().Be("identity.not_provisioned");
    }

    [Fact]
    public async Task TC_104_staff_without_an_invitation_is_not_provisioned_until_an_administrator_invites_them()
    {
        RequireStack();
        var admin = await stack.AdminAsync(Ct);
        var teacher = await stack.RegisterAsync(stack.StaffAddress("profesor"), Ct);

        var before = await stack.Get(teacher, "/api/v1/me", Ct);
        var invited = await stack.Post(admin, "/api/v1/users/invitations", new InvitationRequest([new InvitationRow(teacher.Email, "teacher")]), Ct);
        var after = await stack.Get(teacher, "/api/v1/me", Ct);

        before.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await AuthStackFixture.ProblemCodeAsync(before, Ct)).Should().Be("identity.not_provisioned");
        invited.StatusCode.Should().Be(HttpStatusCode.Accepted, because: await invited.Content.ReadAsStringAsync(Ct));
        after.StatusCode.Should().Be(HttpStatusCode.OK, because: await after.Content.ReadAsStringAsync(Ct));
        var me = await after.Content.ReadFromJsonAsync<MeDto>(Ct);
        me!.Roles.Select(r => r.Role).Should().Contain("teacher");
    }

    [Fact]
    public async Task TC_104_a_a_call_to_the_hook_without_a_valid_signature_is_refused()
    {
        RequireStack();

        using var response = await stack.Api.PostAsync(
            "/api/v1/auth/hooks/before-user-created",
            new StringContent("""{"user":{"email":"x@ura.example"}}""", System.Text.Encoding.UTF8, "application/json"),
            Ct);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
