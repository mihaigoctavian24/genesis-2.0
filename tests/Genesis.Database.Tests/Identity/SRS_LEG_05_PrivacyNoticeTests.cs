using System.Net;
using System.Text;
using Genesis.Api.Infrastructure.Auth;
using Genesis.Contracts.Errors;
using Genesis.Contracts.Identity;
using Genesis.Database.Tests.Identity.Infrastructure;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Identity;

/// <summary>
/// SRS-LEG-05 and D-13: the server keeps which version of the privacy notice each account confirmed. <c>GET /me</c> reports
/// the version in force and the one seen, and <c>POST /me/privacy-notice</c> confirms only the current version, once.
/// </summary>
public sealed class SRS_LEG_05_PrivacyNoticeTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Current = "2027-01-v1";

    private TestDatabase _database = null!;
    private Scenario _scenario = null!;
    private IdentityApiFactory _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _database = await postgres.CloneAsync(nameof(SRS_LEG_05_PrivacyNoticeTests));
        _scenario = await ScenarioBuilder.BuildAsync(_database);
        await ProvisioningSeed.InstitutionAsync(_database);
        _factory = new IdentityApiFactory(_database);
    }

    public async ValueTask DisposeAsync()
    {
        _factory.Dispose();
        await _database.DisposeAsync();
    }

    private async Task<(Guid User, string Email)> UserWithAsync(string role)
    {
        var user = Guid.CreateVersion7();
        var email = $"{user:N}@ura.example";
        await IdentitySeed.UserAsync(_database, email: email, id: user);
        await IdentitySeed.RoleAsync(_database, user, role, role is AppRoles.FacultySecretariat or AppRoles.DeanOffice ? _scenario.F1 : null);
        return (user, email);
    }

    private static StringContent Confirm(string version) =>
        new($$"""{"version":"{{version}}"}""", Encoding.UTF8, "application/json");

    private Task<long> EventsAsync(Guid user) =>
        ProvisioningSeed.ScalarAsync<long>(
            _database,
            "SELECT count(*) FROM genesis.audit_event WHERE entity = 'app_user' AND entity_id = $1 AND action = 'privacy_notice.confirmed'",
            user);

    [Fact]
    public async Task A_new_account_sees_the_current_version_and_no_seen_version()
    {
        var (user, email) = await UserWithAsync(AppRoles.Teacher);

        var me = await _factory.CreateClientFor(user, email).GetFromJsonAsync<MeDto>("/api/v1/me", Ct);

        me!.PrivacyNotice.Should().Be(new PrivacyNoticeDto(Current, null));
    }

    [Fact]
    public async Task Confirming_the_current_version_records_it_on_the_server()
    {
        var (user, email) = await UserWithAsync(AppRoles.Student);
        using var client = _factory.CreateClientFor(user, email);

        var response = await client.PostAsync("/api/v1/me/privacy-notice", Confirm(Current), Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        (await response.Content.ReadFromJsonAsync<MeDto>(Ct))!.PrivacyNotice.Should().Be(new PrivacyNoticeDto(Current, Current));
        (await client.GetFromJsonAsync<MeDto>("/api/v1/me", Ct))!.PrivacyNotice.SeenVersion.Should().Be(Current);
        (await ProvisioningSeed.ScalarAsync<string>(_database, "SELECT privacy_notice_version FROM genesis.app_user WHERE id = $1", user)).Should().Be(Current);
    }

    [Fact]
    public async Task Confirming_again_is_idempotent_and_keeps_the_first_moment_and_a_single_audit_event()
    {
        var (user, email) = await UserWithAsync(AppRoles.Teacher);
        using var client = _factory.CreateClientFor(user, email);
        (await client.PostAsync("/api/v1/me/privacy-notice", Confirm(Current), Ct)).StatusCode.Should().Be(HttpStatusCode.OK);
        var first = await ProvisioningSeed.ScalarAsync<string>(_database, "SELECT privacy_notice_seen_at::text FROM genesis.app_user WHERE id = $1", user);

        var again = await client.PostAsync("/api/v1/me/privacy-notice", Confirm(Current), Ct);

        again.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ProvisioningSeed.ScalarAsync<string>(_database, "SELECT privacy_notice_seen_at::text FROM genesis.app_user WHERE id = $1", user)).Should().Be(first);
        (await EventsAsync(user)).Should().Be(1);
    }

    [Fact]
    public async Task Confirming_writes_an_audit_event_with_the_version_and_the_actor()
    {
        var (user, email) = await UserWithAsync(AppRoles.FacultySecretariat);

        (await _factory.CreateClientFor(user, email).PostAsync("/api/v1/me/privacy-notice", Confirm(Current), Ct)).StatusCode.Should().Be(HttpStatusCode.OK);

        (await ProvisioningSeed.ScalarAsync<Guid>(
            _database,
            "SELECT actor_id FROM genesis.audit_event WHERE entity = 'app_user' AND entity_id = $1 AND action = 'privacy_notice.confirmed'",
            user)).Should().Be(user);
        (await ProvisioningSeed.ScalarAsync<string>(
            _database,
            "SELECT diff::text FROM genesis.audit_event WHERE entity = 'app_user' AND entity_id = $1 AND action = 'privacy_notice.confirmed'",
            user)).Should().Contain(Current).And.NotContain(email);
    }

    [Theory]
    [InlineData("2020-01-v0")]
    [InlineData("")]
    [InlineData("2027-01-V1")]
    public async Task Any_other_version_is_refused_with_422_and_changes_nothing(string version)
    {
        var (user, email) = await UserWithAsync(AppRoles.Teacher);

        var response = await _factory.CreateClientFor(user, email).PostAsync("/api/v1/me/privacy-notice", Confirm(version), Ct);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        var problem = await response.Content.ReadFromJsonAsync<GenesisProblem>(Ct);
        problem!.Code.Should().Be("identity.privacy_notice.version_mismatch");
        problem.Errors.Should().ContainKey("version");
        (await ProvisioningSeed.ScalarAsync<string?>(_database, "SELECT privacy_notice_version FROM genesis.app_user WHERE id = $1", user)).Should().BeNull();
        (await EventsAsync(user)).Should().Be(0);
    }

    [Fact]
    public async Task An_elevated_role_in_a_first_factor_session_may_confirm()
    {
        var (user, email) = await UserWithAsync(AppRoles.Admin);

        var response = await _factory.CreateClientFor(user, email, "aal1").PostAsync("/api/v1/me/privacy-notice", Confirm(Current), Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task An_anonymous_caller_gets_401()
    {
        using var anonymous = _factory.CreateClient();

        var response = await anonymous.PostAsync("/api/v1/me/privacy-notice", Confirm(Current), Ct);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
