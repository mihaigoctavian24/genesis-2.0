using System.Net;
using System.Net.Http.Headers;
using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Database.Tests.Identity.Infrastructure;
using Genesis.Database.Tests.Infrastructure;
using Genesis.TestSupport;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Genesis.Database.Tests.Identity;

/// <summary>
/// SRS-IAM-03 and Pitfall 7: two simultaneous first requests of the same subject end with one account and both succeed; the
/// one that loses the race on the unique key re-reads in a fresh scope.
/// </summary>
public sealed class SRS_IAM_03_ProvisioningRaceTests(PostgresFixture postgres) : IAsyncLifetime
{
    private TestDatabase _database = null!;
    private IdentityApiFactory _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _database = await postgres.CloneAsync(nameof(SRS_IAM_03_ProvisioningRaceTests));
        await ProvisioningSeed.InstitutionAsync(_database);
        _factory = new IdentityApiFactory(_database);
    }

    public async ValueTask DisposeAsync()
    {
        _factory.Dispose();
        await _database.DisposeAsync();
    }

    [Fact]
    public async Task Two_simultaneous_first_requests_leave_one_account_and_both_answer_200()
    {
        var sub = Guid.CreateVersion7();
        var inviter = await IdentitySeed.UserAsync(_database, email: "inviter@ura.example");
        await IdentitySeed.RoleAsync(_database, inviter, AppRoles.Admin);
        await ProvisioningSeed.InvitationAsync(_database, "race@ura.example", """[{"role":"teacher"}]""", inviter);

        // The delay holds the winner's transaction open, so the other request reaches the unique key while it is uncommitted.
        using var slow = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<IUserProvisioningParticipant, SlowParticipant>()));
        using var first = ClientFor(slow, sub);
        using var second = ClientFor(slow, sub);

        var responses = await Task.WhenAll(first.GetAsync("/api/v1/me", Ct), second.GetAsync("/api/v1/me", Ct));

        foreach (var response in responses)
        {
            response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        }

        (await ProvisioningSeed.ScalarAsync<long>(_database, "SELECT count(*) FROM genesis.app_user WHERE id = $1", sub)).Should().Be(1);
        (await ProvisioningSeed.ScalarAsync<long>(_database, "SELECT count(*) FROM genesis.role_assignment WHERE user_id = $1", sub)).Should().Be(1);
    }

    private HttpClient ClientFor(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> host, Guid sub)
    {
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            _factory.Issuer.CreateToken(sub.ToString(), extraClaims: SupabaseClaims.For("race@ura.example")));
        return client;
    }

    private sealed class SlowParticipant : IUserProvisioningParticipant
    {
        public Task OnUserProvisionedAsync(IUnitOfWorkScope scope, ProvisionedUser user, CancellationToken ct) =>
            Task.Delay(TimeSpan.FromMilliseconds(700), ct);
    }
}
