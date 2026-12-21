using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Realtime;
using Genesis.Contracts.Identity;
using Genesis.Database.Tests.Identity.Infrastructure;
using Genesis.Database.Tests.Infrastructure;
using Genesis.TestSupport;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;

namespace Genesis.Database.Tests.Identity;

/// <summary>
/// TC-75 (D-25, SRS-IAM-05, SRS-IAM-08): a user's open real-time connections end as soon as their access changes, on the
/// instance that committed the change and on every other one; a reconnect is judged again by the active-caller gate; one
/// user holds at most five connections; the faculty groups of the test hub follow the faculty-scope rules. Real Kestrel hosts
/// and real WebSocket connections, sharing one database and one Redis.
/// </summary>
public sealed class TC75_RealtimeRevocationTests(PostgresFixture postgres, RedisFixture redis) : IAsyncLifetime
{
    private static readonly TimeSpan Within = TimeSpan.FromSeconds(10);

    private readonly List<IAsyncDisposable> _connections = [];
    private TestDatabase _database = null!;
    private Scenario _scenario = null!;
    private IdentityApiFactory _host1 = null!;
    private IdentityApiFactory? _host2;
    private HttpClient _admin = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _database = await postgres.CloneAsync(nameof(TC75_RealtimeRevocationTests));
        _scenario = await ScenarioBuilder.BuildAsync(_database);
        await ProvisioningSeed.InstitutionAsync(_database);
        _host1 = Listening(new IdentityApiFactory(_database, redis.ConnectionString));
        var adminId = Guid.CreateVersion7();
        var adminEmail = $"{adminId:N}@ura.example";
        await IdentitySeed.UserAsync(_database, email: adminEmail, id: adminId);
        await IdentitySeed.RoleAsync(_database, adminId, AppRoles.Admin);
        _admin = _host1.CreateClientFor(adminId, adminEmail, "aal2");
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var connection in _connections)
        {
            await connection.DisposeAsync();
        }

        _admin.Dispose();
        _host1.Dispose();
        _host2?.Dispose();
        await _database.DisposeAsync();
    }

    private static IdentityApiFactory Listening(IdentityApiFactory factory)
    {
        factory.UseKestrel(0);
        factory.StartServer();
        return factory;
    }

    private async Task<(Guid Id, string Email)> UserAsync(string role, Guid? faculty = null, string status = "active")
    {
        var id = Guid.CreateVersion7();
        var email = $"{id:N}@ura.example";
        await IdentitySeed.UserAsync(_database, status, email, id);
        await IdentitySeed.RoleAsync(_database, id, role, faculty);
        return (id, email);
    }

    private HubConnection Connect(IdentityApiFactory host, Guid user, string email)
    {
        using var probe = host.CreateClient();
        var token = host.Issuer.CreateToken(user.ToString(), extraClaims: SupabaseClaims.For(email));
        var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(probe.BaseAddress!, RealtimeSetup.HubPath), options =>
            {
                options.AccessTokenProvider = () => Task.FromResult<string?>(token);
                options.Transports = HttpTransportType.WebSockets;
                options.SkipNegotiation = false;
            })
            .Build();
        _connections.Add(connection);
        return connection;
    }

    private static Task<Exception?> ClosedAsync(HubConnection connection)
    {
        var closed = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.Closed += error =>
        {
            closed.TrySetResult(error);
            return Task.CompletedTask;
        };
        return closed.Task;
    }

    private static async Task<string> ETagAsync(HttpClient client, Guid user)
    {
        var response = await client.GetAsync($"/api/v1/users/{user}", Ct);
        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        return response.Headers.ETag!.ToString();
    }

    private static async Task ReplaceRolesAsync(HttpClient client, Guid user, params RoleGrantDto[] roles)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/users/{user}/roles") { Content = JsonContent.Create(new UserRolesUpdate(roles)) };
        request.Headers.IfMatch.Add(EntityTagHeaderValue.Parse(await ETagAsync(client, user)));
        var response = await client.SendAsync(request, Ct);
        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
    }

    private static async Task<HttpStatusCode> StartRefusalAsync(HubConnection connection)
    {
        var thrown = await Assert.ThrowsAsync<HttpRequestException>(() => connection.StartAsync(Ct));
        return thrown.StatusCode!.Value;
    }

    private static StringContent Reason(string reason) => new($$"""{"reason":"{{reason}}"}""", Encoding.UTF8, "application/json");

    private static RoleGrantDto Grant(string role, Guid? faculty = null) => new(role, faculty, null);

    [Fact]
    public async Task TC_75_a_a_role_change_closes_the_connection_and_the_reconnect_follows_the_account_state()
    {
        var (kept, keptEmail) = await UserAsync(AppRoles.Teacher, _scenario.F1);
        var (suspended, suspendedEmail) = await UserAsync(AppRoles.Teacher, _scenario.F1);

        var keptConnection = Connect(_host1, kept, keptEmail);
        await keptConnection.StartAsync(Ct);
        keptConnection.State.Should().Be(HubConnectionState.Connected);
        var keptClosed = ClosedAsync(keptConnection);
        await ReplaceRolesAsync(_admin, kept, Grant(AppRoles.Student));
        await keptClosed.WaitAsync(Within, Ct);
        keptConnection.State.Should().Be(HubConnectionState.Disconnected);

        // The account is still active, so the same token is accepted again.
        await keptConnection.StartAsync(Ct);
        keptConnection.State.Should().Be(HubConnectionState.Connected);

        var suspendedConnection = Connect(_host1, suspended, suspendedEmail);
        await suspendedConnection.StartAsync(Ct);
        var suspendedClosed = ClosedAsync(suspendedConnection);
        (await _admin.PostAsync($"/api/v1/users/{suspended}/suspend", Reason("anchetă"), Ct)).StatusCode.Should().Be(HttpStatusCode.OK);
        await suspendedClosed.WaitAsync(Within, Ct);
        (await StartRefusalAsync(suspendedConnection)).Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task TC_75_b_deactivation_closes_the_connection_and_the_negotiate_is_refused_as_not_provisioned()
    {
        var (teacher, email) = await UserAsync(AppRoles.Teacher, _scenario.F1);
        var connection = Connect(_host1, teacher, email);
        await connection.StartAsync(Ct);
        var closed = ClosedAsync(connection);

        (await _admin.PostAsync($"/api/v1/users/{teacher}/deactivate", Reason("plecat"), Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        await closed.WaitAsync(Within, Ct);
        (await StartRefusalAsync(connection)).Should().Be(HttpStatusCode.Forbidden);

        using var negotiate = _host1.CreateClientFor(teacher, email);
        var response = await negotiate.PostAsync($"{RealtimeSetup.HubPath}/negotiate?negotiateVersion=1", null, Ct);
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await response.Content.ReadAsStringAsync(Ct)).Should().Contain("identity.not_provisioned");
    }

    [Fact]
    public async Task Changing_the_language_or_the_display_name_keeps_the_connection_open()
    {
        var (teacher, email) = await UserAsync(AppRoles.Teacher, _scenario.F1);
        var connection = Connect(_host1, teacher, email);
        await connection.StartAsync(Ct);
        var closed = ClosedAsync(connection);
        using var client = _host1.CreateClientFor(teacher, email);

        var patched = await client.PatchAsync("/api/v1/me", new StringContent("""{"language":"en","displayName":"Ana"}""", Encoding.UTF8, "application/json"), Ct);

        patched.StatusCode.Should().Be(HttpStatusCode.OK, because: await patched.Content.ReadAsStringAsync(Ct));
        (await Task.WhenAny(closed, Task.Delay(TimeSpan.FromSeconds(2), Ct))).Should().NotBeSameAs(closed);
        connection.State.Should().Be(HubConnectionState.Connected);
    }

    [Fact]
    public async Task TC_75_c_a_change_committed_on_one_instance_closes_the_connection_held_by_another()
    {
        _host2 = Listening(new IdentityApiFactory(_database, redis.ConnectionString));
        var (teacher, email) = await UserAsync(AppRoles.Teacher, _scenario.F1);
        var connection = Connect(_host2, teacher, email);
        await connection.StartAsync(Ct);
        var closed = ClosedAsync(connection);

        await ReplaceRolesAsync(_admin, teacher, Grant(AppRoles.Student));

        await closed.WaitAsync(Within, Ct);
    }

    [Fact]
    public async Task TC_75_d_the_faculty_group_follows_the_scope_rules_and_ends_with_the_role()
    {
        var (secretariat, email) = await UserAsync(AppRoles.FacultySecretariat, _scenario.F1);
        var connection = Connect(_host1, secretariat, email);
        await connection.StartAsync(Ct);

        await connection.InvokeAsync("JoinFacultyTestGroup", _scenario.F1, Ct);
        var refused = await Assert.ThrowsAsync<HubException>(() => connection.InvokeAsync("JoinFacultyTestGroup", _scenario.F2, Ct));
        refused.Message.Should().Contain("Not allowed");

        var closed = ClosedAsync(connection);
        await ReplaceRolesAsync(_admin, secretariat, Grant(AppRoles.Teacher, _scenario.F1));
        await closed.WaitAsync(Within, Ct);
    }

    [Fact]
    public async Task A_sixth_simultaneous_connection_of_one_user_is_closed_and_the_first_five_stay()
    {
        var (teacher, email) = await UserAsync(AppRoles.Teacher, _scenario.F1);
        var first = new List<HubConnection>();
        for (var i = 0; i < HubConnectionRegistry.MaxConnectionsPerUser; i++)
        {
            var connection = Connect(_host1, teacher, email);
            await connection.StartAsync(Ct);
            first.Add(connection);
        }

        var sixth = Connect(_host1, teacher, email);
        var closed = ClosedAsync(sixth);
        await sixth.StartAsync(Ct);
        await closed.WaitAsync(Within, Ct);

        first.Should().OnlyContain(c => c.State == HubConnectionState.Connected);
    }

    [Fact]
    public async Task The_query_string_token_is_taken_only_on_the_hub_path()
    {
        var (teacher, email) = await UserAsync(AppRoles.Teacher, _scenario.F1);
        var token = _host1.Issuer.CreateToken(teacher.ToString(), extraClaims: SupabaseClaims.For(email));
        using var anonymous = _host1.CreateClient();

        var api = await anonymous.GetAsync($"/api/v1/me?access_token={token}", Ct);
        var hub = await anonymous.PostAsync($"{RealtimeSetup.HubPath}/negotiate?negotiateVersion=1&access_token={token}", null, Ct);
        var hubWithout = await anonymous.PostAsync($"{RealtimeSetup.HubPath}/negotiate?negotiateVersion=1", null, Ct);

        api.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        hub.StatusCode.Should().Be(HttpStatusCode.OK, because: await hub.Content.ReadAsStringAsync(Ct));
        hubWithout.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
