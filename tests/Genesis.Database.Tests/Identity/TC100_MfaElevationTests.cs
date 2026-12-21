using System.Net;
using Genesis.Api.Infrastructure.Auth;
using Genesis.Contracts.Calendar;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Identity.Infrastructure;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Identity;

/// <summary>
/// TC-100 b/c and SRS-IAM-10: a privileged endpoint answers <c>403 auth.mfa_required</c> to an account that holds the role
/// but signed in with one factor, allows it with a second factor, and answers a plain 403 to an account without the role.
/// </summary>
public sealed class TC100_MfaElevationTests(PostgresFixture postgres) : IAsyncLifetime
{
    private TestDatabase _database = null!;
    private IdentityApiFactory _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _database = await postgres.CloneAsync(nameof(TC100_MfaElevationTests));
        _factory = new IdentityApiFactory(_database);
    }

    public async ValueTask DisposeAsync()
    {
        _factory.Dispose();
        await _database.DisposeAsync();
    }

    private static AcademicYearCreate NewYear(string label) =>
        new(label, new DateOnly(2027, 9, 27), new DateOnly(2028, 9, 30), null, null);

    private async Task<(Guid User, string Email)> UserWithAsync(string role)
    {
        var user = Guid.CreateVersion7();
        var email = $"{user:N}@ura.example";
        await IdentitySeed.UserAsync(_database, email: email, id: user);
        await IdentitySeed.RoleAsync(_database, user, role);
        return (user, email);
    }

    private async Task<int> YearCountAsync()
    {
        await using var session = await Session.BeginAsync(_database, DatabaseRoles.Migrator);
        return await session.ScalarAsync<int>("SELECT count(*)::int FROM academic_year");
    }

    [Fact]
    public async Task TC_100_b_a_general_secretariat_session_with_one_factor_is_asked_for_the_second_factor()
    {
        var (user, email) = await UserWithAsync(AppRoles.GeneralSecretariat);

        var response = await _factory.CreateClientFor(user, email, "aal1").PostAsJsonAsync("/api/v1/academic-years", NewYear("2027-2028"), Ct);

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.Forbidden, "auth.mfa_required", Ct);
        (await YearCountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task TC_100_b_an_admin_session_with_one_factor_is_asked_for_the_second_factor()
    {
        var (user, email) = await UserWithAsync(AppRoles.Admin);

        var response = await _factory.CreateClientFor(user, email, "aal1").PostAsJsonAsync("/api/v1/academic-years", NewYear("2027-2028"), Ct);

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.Forbidden, "auth.mfa_required", Ct);
    }

    [Fact]
    public async Task TC_100_c_the_same_account_in_a_second_factor_session_is_allowed()
    {
        var (user, email) = await UserWithAsync(AppRoles.GeneralSecretariat);

        var response = await _factory.CreateClientFor(user, email, "aal2").PostAsJsonAsync("/api/v1/academic-years", NewYear("2027-2028"), Ct);

        response.StatusCode.Should().Be(HttpStatusCode.Created, because: await response.Content.ReadAsStringAsync(Ct));
        (await YearCountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task TC_100_a_caller_without_the_role_gets_a_plain_403_even_in_a_second_factor_session()
    {
        var (user, email) = await UserWithAsync(AppRoles.Teacher);

        var response = await _factory.CreateClientFor(user, email, "aal2").PostAsJsonAsync("/api/v1/academic-years", NewYear("2027-2028"), Ct);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var problem = await response.Content.ReadFromJsonAsync<Genesis.Contracts.Errors.GenesisProblem>(Ct);
        problem!.Code.Should().NotBe("auth.mfa_required");
    }
}
