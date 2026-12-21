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
/// SRS-IAM-03 and Pitfall 7: two simultaneous first requests of the same subject end with one account and both succeed: the
/// second waits on the address lock while the first is uncommitted and then finds the account; a subject whose address
/// belongs to another account hits the unique key and stays not provisioned.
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

        // The participant holds the first transaction open, with the account inserted but not committed, and says when it
        // got there; only then does the second request start, so the two always overlap.
        var participant = new SlowParticipant();
        using var slow = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<IUserProvisioningParticipant>(participant)));
        using var first = ClientFor(slow, sub, "race@ura.example");
        using var second = ClientFor(slow, sub, "race@ura.example");

        var firstResponse = first.GetAsync("/api/v1/me", Ct);
        await participant.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        var secondResponse = second.GetAsync("/api/v1/me", Ct);
        var responses = await Task.WhenAll(firstResponse, secondResponse);

        foreach (var response in responses)
        {
            response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        }

        participant.Calls.Should().Be(1, because: "the second request waited and found the account instead of provisioning it again");
        (await ProvisioningSeed.ScalarAsync<long>(_database, "SELECT count(*) FROM genesis.app_user WHERE id = $1", sub)).Should().Be(1);
        (await ProvisioningSeed.ScalarAsync<long>(_database, "SELECT count(*) FROM genesis.role_assignment WHERE user_id = $1", sub)).Should().Be(1);
    }

    [Fact]
    public async Task A_subject_whose_address_belongs_to_another_account_hits_the_unique_key_and_stays_not_provisioned()
    {
        // The account was deleted and created again at the provider, so the token carries a new subject for the same address.
        await IdentitySeed.UserAsync(_database, email: "taken@stud.ura.example");
        using var client = ClientFor(_factory, Guid.CreateVersion7(), "taken@stud.ura.example");

        var response = await client.GetAsync("/api/v1/me", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await response.Content.ReadAsStringAsync(Ct)).Should().Contain("identity.not_provisioned");
        _factory.Logs.Lines.Should().Contain(line => line.Contains("belongs to another account", StringComparison.Ordinal))
            .And.NotContain(line => line.Contains("taken@", StringComparison.Ordinal));
    }

    private HttpClient ClientFor(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> host, Guid sub, string email)
    {
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            _factory.Issuer.CreateToken(sub.ToString(), extraClaims: SupabaseClaims.For(email)));
        return client;
    }

    private sealed class SlowParticipant : IUserProvisioningParticipant
    {
        private int _calls;

        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int Calls => Volatile.Read(ref _calls);

        public async Task OnUserProvisionedAsync(IUnitOfWorkScope scope, ProvisionedUser user, CancellationToken ct)
        {
            Interlocked.Increment(ref _calls);
            Entered.TrySetResult();
            await Task.Delay(TimeSpan.FromMilliseconds(700), ct);
        }
    }
}
