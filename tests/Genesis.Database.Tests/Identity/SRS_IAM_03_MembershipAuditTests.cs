using System.Net;
using System.Text;
using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Database.Tests.Identity.Infrastructure;
using Genesis.Database.Tests.Infrastructure;
using Genesis.TestSupport;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Genesis.Database.Tests.Identity;

/// <summary>
/// SRS-IAM-03 and N-05: linking and unlinking a student, and the conversion of pending links at the first sign-in, are
/// written to the audit trail in the transaction of the change itself, so the event is there exactly when the change is.
/// </summary>
public sealed class SRS_IAM_03_MembershipAuditTests(PostgresFixture postgres, RedisFixture redis) : IAsyncLifetime
{
    private TestDatabase _database = null!;
    private Scenario _scenario = null!;
    private IdentityApiFactory _factory = null!;
    private Guid _inviter;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Guid Group => _scenario.LeafGroup;

    public async ValueTask InitializeAsync()
    {
        _database = await postgres.CloneAsync(nameof(SRS_IAM_03_MembershipAuditTests));
        _scenario = await ScenarioBuilder.BuildAsync(_database);
        await ProvisioningSeed.InstitutionAsync(_database);
        _factory = new IdentityApiFactory(_database, redis.ConnectionString);
        _inviter = await IdentitySeed.UserAsync(_database, email: "inviter@ura.example");
    }

    public async ValueTask DisposeAsync()
    {
        _factory.Dispose();
        await _database.DisposeAsync();
    }

    private static StringContent Body(string email) => new($$"""{"email":"{{email}}"}""", Encoding.UTF8, "application/json");

    private static string Students(Guid group) => $"/api/v1/groups/{group}/students";

    private Task<long> EventsAsync(string entity, string action, Guid entityId) =>
        ProvisioningSeed.ScalarAsync<long>(
            _database,
            "SELECT count(*) FROM genesis.audit_event WHERE entity = $1 AND action = $2 AND entity_id = $3",
            entity,
            action,
            entityId);

    private Task<long> AllEventsAsync() =>
        ProvisioningSeed.ScalarAsync<long>(
            _database,
            "SELECT count(*) FROM genesis.audit_event WHERE entity IN ('student_membership','pending_student_membership')");

    private async Task<(Guid Id, HttpClient Client)> SecretaryAsync()
    {
        var id = Guid.CreateVersion7();
        var email = $"{id:N}@ura.example";
        await IdentitySeed.UserAsync(_database, email: email, id: id);
        await IdentitySeed.RoleAsync(_database, id, AppRoles.FacultySecretariat, _scenario.F1);
        return (id, _factory.CreateClientFor(id, email, "aal2"));
    }

    private async Task<(Guid Id, string Email)> StudentAsync()
    {
        var id = Guid.CreateVersion7();
        var email = $"s{id:N}@{ProvisioningSeed.StudentDomain}";
        await IdentitySeed.UserAsync(_database, email: email, id: id);
        await IdentitySeed.RoleAsync(_database, id, AppRoles.Student);
        return (id, email);
    }

    [Fact]
    public async Task Linking_an_existing_student_and_unlinking_them_each_write_an_audit_row_for_the_actor_and_faculty()
    {
        var (secretary, client) = await SecretaryAsync();
        var (student, email) = await StudentAsync();

        (await client.PostAsync(Students(Group), Body(email), Ct)).StatusCode.Should().Be(HttpStatusCode.OK);

        (await EventsAsync("student_membership", "create", student)).Should().Be(1);
        (await ProvisioningSeed.ScalarAsync<Guid>(
            _database,
            "SELECT actor_id FROM genesis.audit_event WHERE entity = 'student_membership' AND entity_id = $1",
            student)).Should().Be(secretary);
        (await ProvisioningSeed.ScalarAsync<Guid>(
            _database,
            "SELECT faculty_id FROM genesis.audit_event WHERE entity = 'student_membership' AND entity_id = $1",
            student)).Should().Be(_scenario.F1);

        (await client.DeleteAsync($"{Students(Group)}/{student}", Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await EventsAsync("student_membership", "delete", student)).Should().Be(1);
    }

    [Fact]
    public async Task A_pending_link_and_its_removal_are_audited_without_the_address()
    {
        var (_, client) = await SecretaryAsync();
        var email = $"wait{Guid.CreateVersion7():N}@{ProvisioningSeed.StudentDomain}";

        (await client.PostAsync(Students(Group), Body(email), Ct)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await EventsAsync("pending_student_membership", "create", Group)).Should().Be(1);

        (await client.PostAsync($"{Students(Group)}/pending/remove", Body(email), Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await EventsAsync("pending_student_membership", "delete", Group)).Should().Be(1);

        (await ProvisioningSeed.ScalarAsync<long>(
            _database,
            "SELECT count(*) FROM genesis.audit_event WHERE entity = 'pending_student_membership' AND diff::text ILIKE '%' || $1 || '%'",
            email)).Should().Be(0);
    }

    [Fact]
    public async Task A_repeated_add_and_a_refused_add_write_no_audit_row()
    {
        var (_, client) = await SecretaryAsync();
        var (student, email) = await StudentAsync();
        await client.PostAsync(Students(Group), Body(email), Ct);
        var before = await AllEventsAsync();

        (await client.PostAsync(Students(Group), Body(email), Ct)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.PostAsync(Students(Group), Body("prof@ura.example"), Ct)).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await client.DeleteAsync($"{Students(Group)}/{Guid.CreateVersion7()}", Ct)).StatusCode.Should().Be(HttpStatusCode.NotFound);

        (await AllEventsAsync()).Should().Be(before);
        (await EventsAsync("student_membership", "create", student)).Should().Be(1);
    }

    [Fact]
    public async Task The_first_sign_in_converts_a_pending_link_and_audits_the_membership_and_the_removal_of_the_pending_row()
    {
        var (_, client) = await SecretaryAsync();
        var email = $"ana{Guid.CreateVersion7():N}@{ProvisioningSeed.StudentDomain}";
        await client.PostAsync(Students(Group), Body(email), Ct);

        var ana = Guid.CreateVersion7();
        using var anaClient = _factory.CreateClientFor(ana, email);
        (await anaClient.GetAsync("/api/v1/me", Ct)).StatusCode.Should().Be(HttpStatusCode.OK);

        (await EventsAsync("student_membership", "create", ana)).Should().Be(1);
        (await EventsAsync("pending_student_membership", "delete", Group)).Should().Be(1);
        (await ProvisioningSeed.ScalarAsync<string>(
            _database,
            "SELECT diff->>'source' FROM genesis.audit_event WHERE entity = 'student_membership' AND entity_id = $1",
            ana)).Should().Be("first_sign_in");
        (await ProvisioningSeed.ScalarAsync<string>(
            _database,
            "SELECT actor_kind FROM genesis.audit_event WHERE entity = 'student_membership' AND entity_id = $1",
            ana)).Should().Be("system");
    }

    [Fact]
    public async Task A_failed_first_sign_in_rolls_back_the_conversion_and_its_audit_rows()
    {
        var (_, client) = await SecretaryAsync();
        var email = $"boom{Guid.CreateVersion7():N}@{ProvisioningSeed.StudentDomain}";
        await client.PostAsync(Students(Group), Body(email), Ct);
        var before = await AllEventsAsync();

        var sub = Guid.CreateVersion7();
        using var failing = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<IUserProvisioningParticipant, ThrowingParticipant>()));
        using var failingClient = ClientOf(failing, sub, email);
        (await failingClient.GetAsync("/api/v1/me", Ct)).StatusCode.Should().Be(HttpStatusCode.InternalServerError);

        (await AllEventsAsync()).Should().Be(before);
        (await ProvisioningSeed.ScalarAsync<long>(_database, "SELECT count(*) FROM genesis.student_membership WHERE user_id = $1", sub)).Should().Be(0);
        (await ProvisioningSeed.ScalarAsync<long>(_database, "SELECT count(*) FROM genesis.pending_student_membership WHERE email = $1", email)).Should().Be(1);
    }

    [Fact]
    public async Task A_link_whose_audit_row_cannot_be_written_does_not_commit()
    {
        var (_, client) = await SecretaryAsync();
        var (student, email) = await StudentAsync();
        var waiting = $"wait{Guid.CreateVersion7():N}@{ProvisioningSeed.StudentDomain}";
        using var failing = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<IAccessAuditSink, ThrowingSink>()));
        using var failingClient = ClientOf(failing, _inviter, "inviter@ura.example", "aal2");
        await IdentitySeed.RoleAsync(_database, _inviter, AppRoles.Admin);

        (await failingClient.PostAsync(Students(Group), Body(email), Ct)).StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        (await failingClient.PostAsync(Students(Group), Body(waiting), Ct)).StatusCode.Should().Be(HttpStatusCode.InternalServerError);

        (await ProvisioningSeed.ScalarAsync<long>(_database, "SELECT count(*) FROM genesis.student_membership WHERE user_id = $1", student)).Should().Be(0);
        (await ProvisioningSeed.ScalarAsync<long>(_database, "SELECT count(*) FROM genesis.pending_student_membership WHERE email = $1", waiting)).Should().Be(0);
        (await AllEventsAsync()).Should().Be(0);
        client.Dispose();
    }

    // A host derived from the factory shares its issuer, so the tokens it signs are accepted.
    private HttpClient ClientOf(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> host, Guid userId, string email, string aal = "aal1")
    {
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue(
            "Bearer",
            _factory.Issuer.CreateToken(userId.ToString(), extraClaims: SupabaseClaims.For(email, aal)));
        return client;
    }

    private sealed class ThrowingParticipant : IUserProvisioningParticipant
    {
        public Task OnUserProvisionedAsync(IUnitOfWorkScope scope, ProvisionedUser user, CancellationToken ct) =>
            throw new InvalidOperationException("participant failure");
    }

    private sealed class ThrowingSink : IAccessAuditSink
    {
        public Task RecordAsync(IUnitOfWorkScope scope, AccessAuditEvent auditEvent, CancellationToken ct) =>
            throw new InvalidOperationException("audit failure");
    }
}
