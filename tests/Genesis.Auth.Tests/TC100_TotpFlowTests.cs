using System.Net;
using Genesis.Auth.Tests.Infrastructure;
using Genesis.Contracts.Calendar;

namespace Genesis.Auth.Tests;

/// <summary>
/// TC-100 a against the real local Auth server: a general-secretariat account is asked for a second factor with a password
/// session, passes with a session raised by an authenticator code, and cannot change its password after an e-mail
/// recovery code before it answers the second factor.
/// </summary>
[Collection(LocalSupabaseAuth.Name)]
[Trait("Category", "SupabaseLocal")]
public sealed class TC100_TotpFlowTests(AuthStackFixture stack)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static void RequireStack() => Assert.SkipUnless(LocalSupabase.Available, LocalSupabase.SkipReason);

    private async Task<TestAccount> InvitedSecretariatAsync(string label)
    {
        var email = stack.StaffAddress(label);
        await stack.InviteInDatabaseAsync(email, "general_secretariat");
        return await stack.RegisterAsync(email, Ct);
    }

    [Fact]
    public async Task TC_100_a_a_password_session_is_asked_for_the_second_factor_and_an_authenticator_session_is_allowed()
    {
        RequireStack();
        var account = await InvitedSecretariatAsync("sg-totp");
        var year = new AcademicYearCreate("2027-2028", new DateOnly(2027, 9, 27), new DateOnly(2028, 9, 30), null, null);

        var firstFactorOnly = await stack.Post(account, "/api/v1/academic-years", year, Ct);
        await stack.EnrolTotpAsync(account, Ct);
        var secondFactor = await stack.Post(account, "/api/v1/academic-years", year, Ct);

        firstFactorOnly.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await AuthStackFixture.ProblemCodeAsync(firstFactorOnly, Ct)).Should().Be("auth.mfa_required");
        secondFactor.StatusCode.Should().Be(HttpStatusCode.Created, because: await secondFactor.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task TC_100_a_a_wrong_authenticator_code_does_not_raise_the_session()
    {
        RequireStack();
        var account = await InvitedSecretariatAsync("sg-gresit");
        await stack.EnrolTotpAsync(account, Ct);
        var challenge = await stack.Auth.ChallengeAsync(account.AccessToken, account.FactorId!, Ct);
        var current = Totp.StepOf(DateTimeOffset.UtcNow);
        var wrong = Totp.GenerateForStep(account.TotpSecret!, current + 40);

        var verified = await stack.Auth.VerifyFactorAsync(account.AccessToken, account.FactorId!, challenge.Text("id")!, wrong, Ct);

        verified.Status.Should().Be(HttpStatusCode.UnprocessableEntity, because: verified.Describe());
        verified.Has("access_token").Should().BeFalse();
    }

    [Fact]
    public async Task TC_100_a_a_password_session_of_an_account_with_an_authenticator_cannot_change_the_password()
    {
        RequireStack();
        var account = await InvitedSecretariatAsync("sg-parola");
        await stack.EnrolTotpAsync(account, Ct);

        // A new password sign-in: the session is aal1 until the authenticator code is given.
        var login = await stack.Auth.PasswordLoginAsync(account.Email, AuthStackFixture.Password, Ct);
        login.Status.Should().Be(HttpStatusCode.OK, because: login.Describe());
        var refused = await stack.Auth.UpdatePasswordAsync(login.Text("access_token")!, "Parola-noua-de-test-2027D", Ct);

        refused.Status.Should().Be(HttpStatusCode.Unauthorized, because: refused.Describe());
        refused.Text("error_code").Should().Be("insufficient_aal");
    }

    [Fact]
    public async Task TC_100_a_after_an_e_mail_recovery_code_the_password_cannot_change_before_the_second_factor()
    {
        RequireStack();
        var account = await InvitedSecretariatAsync("sg-recuperare");
        await stack.EnrolTotpAsync(account, Ct);
        await stack.Mail.ClearAsync(account.Email, Ct);

        // Wait out the one-minute per-address limit that the sign-up confirmation started.
        GoTrueResponse recover;
        var deadline = DateTimeOffset.UtcNow.AddSeconds(75);
        do
        {
            recover = await stack.Auth.RecoverAsync(account.Email, Ct);
            if (recover.Status == HttpStatusCode.OK)
            {
                break;
            }

            await Task.Delay(TimeSpan.FromSeconds(5), Ct);
        }
        while (DateTimeOffset.UtcNow < deadline);

        recover.Status.Should().Be(HttpStatusCode.OK, because: recover.Describe());
        var code = await stack.Mail.WaitForCodeAsync(account.Email, Ct);
        var session = await stack.Auth.VerifyAsync(account.Email, code, "recovery", Ct);
        session.Status.Should().Be(HttpStatusCode.OK, because: session.Describe());
        var recoveryToken = session.Text("access_token")!;
        const string NewPassword = "Parola-noua-de-test-2027B";

        var beforeSecondFactor = await stack.Auth.UpdatePasswordAsync(recoveryToken, NewPassword, Ct);
        account.AccessToken = recoveryToken;
        await stack.ElevateAsync(account, Ct);
        var afterSecondFactor = await stack.Auth.UpdatePasswordAsync(account.AccessToken, NewPassword, Ct);

        beforeSecondFactor.Status.Should().Be(HttpStatusCode.Unauthorized, because: beforeSecondFactor.Describe());
        beforeSecondFactor.Text("error_code").Should().Be("insufficient_aal");
        afterSecondFactor.Status.Should().Be(HttpStatusCode.OK, because: afterSecondFactor.Describe());
    }
}
