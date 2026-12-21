using System.Net;
using Genesis.Api.Infrastructure.Auth;
using Genesis.Contracts.Errors;
using Genesis.Database.Tests.Identity.Infrastructure;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Identity;

/// <summary>
/// SRS-IAM-08 and D-09: an account that is not active, not provisioned or whose e-mail changed at the provider is refused on
/// every authenticated route with one and the same answer, although its token is still valid.
/// </summary>
public sealed class SRS_IAM_08_ActiveCallerGateTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string NotProvisioned = "identity.not_provisioned";

    private TestDatabase _database = null!;
    private IdentityApiFactory _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _database = await postgres.CloneAsync(nameof(SRS_IAM_08_ActiveCallerGateTests));
        _factory = new IdentityApiFactory(_database);
    }

    public async ValueTask DisposeAsync()
    {
        _factory.Dispose();
        await _database.DisposeAsync();
    }

    private async Task<(Guid User, string Email)> UserAsync(string status)
    {
        var user = Guid.CreateVersion7();
        var email = $"{user:N}@ura.example";
        await IdentitySeed.UserAsync(_database, status, email, user);
        await IdentitySeed.RoleAsync(_database, user, AppRoles.Admin);
        return (user, email);
    }

    private static async Task<GenesisProblem> RefusedAsync(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden, because: await response.Content.ReadAsStringAsync(Ct));
        response.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json");
        var problem = await response.Content.ReadFromJsonAsync<GenesisProblem>(Ct);
        problem!.Code.Should().Be(NotProvisioned);
        return problem;
    }

    [Fact]
    public async Task SRS_IAM_08_an_active_caller_reaches_the_endpoint()
    {
        var (user, email) = await UserAsync("active");

        var response = await _factory.CreateClientFor(user, email, "aal2").GetAsync("/api/v1/me", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task SRS_IAM_08_a_deactivated_admin_with_a_valid_token_is_refused()
    {
        var (user, email) = await UserAsync("deactivated");

        await RefusedAsync(await _factory.CreateClientFor(user, email, "aal2").GetAsync("/api/v1/me", Ct));
        await RefusedAsync(await _factory.CreateClientFor(user, email, "aal2").GetAsync("/api/v1/academic-years", Ct));
    }

    [Fact]
    public async Task SRS_IAM_08_suspended_deactivated_and_not_provisioned_callers_get_the_same_body()
    {
        var (suspended, suspendedEmail) = await UserAsync("suspended");
        var (deactivated, deactivatedEmail) = await UserAsync("deactivated");

        var first = await RefusedAsync(await _factory.CreateClientFor(suspended, suspendedEmail, "aal2").GetAsync("/api/v1/me", Ct));
        var second = await RefusedAsync(await _factory.CreateClientFor(deactivated, deactivatedEmail, "aal2").GetAsync("/api/v1/me", Ct));
        var third = await RefusedAsync(await _factory.CreateClientFor(Guid.CreateVersion7(), "nobody@ura.example", "aal2").GetAsync("/api/v1/me", Ct));

        foreach (var other in new[] { second, third })
        {
            other.Title.Should().Be(first.Title);
            other.Detail.Should().Be(first.Detail);
            other.Status.Should().Be(first.Status);
        }
    }

    [Fact]
    public async Task D_09_a_token_e_mail_different_from_the_account_e_mail_is_refused()
    {
        var (user, _) = await UserAsync("active");

        await RefusedAsync(await _factory.CreateClientFor(user, "other@ura.example", "aal2").GetAsync("/api/v1/me", Ct));
    }

    [Fact]
    public async Task D_09_the_e_mail_comparison_ignores_case_of_the_token()
    {
        var (user, email) = await UserAsync("active");

        var response = await _factory.CreateClientFor(user, email.ToUpperInvariant(), "aal2").GetAsync("/api/v1/me", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Anonymous_requests_are_not_affected_by_the_gate()
    {
        using var anonymous = _factory.CreateClient();

        var me = await anonymous.GetAsync("/api/v1/me", Ct);
        var health = await anonymous.GetAsync("/health", Ct);

        me.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        health.StatusCode.Should().NotBe(HttpStatusCode.Forbidden);
    }
}
