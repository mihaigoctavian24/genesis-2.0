using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using Genesis.Database.Tests.Infrastructure;
using Genesis.Migrator;
using Npgsql;

namespace Genesis.Auth.Tests.Infrastructure;

/// <summary>
/// One migrated PostgreSQL clone initialised for the demo institution, the real API on port 5080 and the clients of the
/// local Auth server and mail catcher. Nothing starts when the stack is not available, so the tests are then skipped.
/// </summary>
public sealed class AuthStackFixture : IAsyncLifetime
{
    public const string Password = "Parola-de-test-2027A";

    /// <summary>
    /// Set to the base address of a running API (a published container, say) to use that API instead of starting one in
    /// process: the stack then only provides the identity provider and the mail catcher, and no database is cloned.
    /// </summary>
    public const string ContainerApiVariable = "GENESIS_API_CONTAINER_URL";

    private static readonly CancellationToken Never = CancellationToken.None;

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(30) };
    private readonly SemaphoreSlim _adminLock = new(1, 1);
    private PostgresFixture? _postgres;
    private TestDatabase? _database;
    private FixedPortApiFactory? _api;
    private TestAccount? _admin;

    /// <summary>Distinguishes the addresses of this run from those of earlier runs, which stay in the local Auth database.</summary>
    public string Run { get; } = Guid.NewGuid().ToString("N")[..10];

    public GoTrueClient Auth { get; private set; } = null!;

    public Mailpit Mail { get; private set; } = null!;

    public HttpClient Api { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        Auth = new GoTrueClient(_http);
        Mail = new Mailpit(_http);
        Api = new HttpClient { BaseAddress = LocalSupabase.ApiBase, Timeout = TimeSpan.FromSeconds(30) };
        if (!LocalSupabase.Available)
        {
            return;
        }

        if (Environment.GetEnvironmentVariable(ContainerApiVariable) is { Length: > 0 } containerApi)
        {
            Api.BaseAddress = new Uri(containerApi);
            return;
        }

        var hookSecret = LocalSupabase.HookSecret();
        _postgres = new PostgresFixture();
        await _postgres.InitializeAsync();
        _database = await _postgres.CloneAsync("auth_stack");

        var log = new StringWriter(CultureInfo.InvariantCulture);
        var init = await MigratorApp.RunAsync(
            ["init", "--file", Path.Combine(AppContext.BaseDirectory, "deploy", "init", "development.json"), "--connection", _database.ConnectionString(DatabaseRoles.Migrator)],
            environment: null, log, Never);
        if (init != 0)
        {
            throw new InvalidOperationException($"init failed ({init}): {log}");
        }

        _api = new FixedPortApiFactory(_database, hookSecret);
        _api.Start();
        await WaitForTemplatesAsync();
    }

    public async ValueTask DisposeAsync()
    {
        Api.Dispose();
        _http.Dispose();
        _adminLock.Dispose();
        if (_api is not null)
        {
            await _api.DisposeAsync();
        }

        if (_database is not null)
        {
            await _database.DisposeAsync();
        }

        if (_postgres is not null)
        {
            await _postgres.DisposeAsync();
        }
    }

    public string StaffAddress(string label) => $"{label}-{Run}@ura.example";

    public string StudentAddress(string label) => $"{label}-{Run}@stud.ura.example";

    /// <summary>
    /// Creates an account through sign-up and the e-mailed code, as a person would: no session until the code is confirmed.
    /// </summary>
    public async Task<TestAccount> RegisterAsync(string email, CancellationToken ct)
    {
        var account = new TestAccount(email, Password);
        await Mail.ClearAsync(email, ct);
        var signUp = await Auth.SignUpAsync(email, Password, ct);
        signUp.Status.Should().Be(System.Net.HttpStatusCode.OK, because: signUp.Describe());
        signUp.Has("access_token").Should().BeFalse(because: "an unconfirmed address gets no session");

        var code = await Mail.WaitForCodeAsync(email, ct);
        var verified = await Auth.VerifyAsync(email, code, "signup", ct);
        verified.Status.Should().Be(System.Net.HttpStatusCode.OK, because: verified.Describe());
        account.AccessToken = verified.Text("access_token") ?? throw new InvalidOperationException("No access token after the code: " + verified.Describe());
        return account;
    }

    /// <summary>An invitation row for <paramref name="email"/>, as <c>init</c> writes the first ones; the first request of that address then provisions it.</summary>
    public async Task InviteInDatabaseAsync(string email, string role)
    {
        await using var connection = await _database!.OpenAsync(DatabaseRoles.Migrator);
        await using var command = new NpgsqlCommand(
            "INSERT INTO genesis.user_invitation (id, email, grants, invited_by, status, created_at, expires_at) "
            + "VALUES ($1, $2, $3::text::jsonb, NULL, 'pending', now() - interval '1 day', now() + interval '30 days')",
            connection);
        command.Parameters.Add(new NpgsqlParameter { Value = Guid.CreateVersion7() });
        command.Parameters.Add(new NpgsqlParameter { Value = email });
        command.Parameters.Add(new NpgsqlParameter { Value = $"[{{\"role\":\"{role}\"}}]" });
        await command.ExecuteNonQueryAsync(Never);
    }

    /// <summary>An administrator with a verified authenticator and an aal2 session; created once per run.</summary>
    public async Task<TestAccount> AdminAsync(CancellationToken ct)
    {
        await _adminLock.WaitAsync(ct);
        try
        {
            if (_admin is null)
            {
                var email = StaffAddress("admin");
                await InviteInDatabaseAsync(email, "admin");
                var admin = await RegisterAsync(email, ct);
                (await Get(admin, "/api/v1/me", ct)).StatusCode.Should().Be(System.Net.HttpStatusCode.OK);
                await EnrolTotpAsync(admin, ct);
                _admin = admin;
            }

            return _admin;
        }
        finally
        {
            _adminLock.Release();
        }
    }

    /// <summary>Enrols and verifies an authenticator app for the account; its token becomes an aal2 token.</summary>
    public async Task EnrolTotpAsync(TestAccount account, CancellationToken ct)
    {
        var enrol = await Auth.EnrollTotpAsync(account.AccessToken, $"app-{Run}", ct);
        enrol.Status.Should().Be(System.Net.HttpStatusCode.OK, because: enrol.Describe());
        account.FactorId = enrol.Text("id");
        account.TotpSecret = enrol.Body.GetProperty("totp").GetProperty("secret").GetString();
        await ElevateAsync(account, ct);
    }

    /// <summary>Answers a challenge of the account's authenticator and keeps the resulting aal2 access token.</summary>
    public async Task<GoTrueResponse> ElevateAsync(TestAccount account, CancellationToken ct)
    {
        var challenge = await Auth.ChallengeAsync(account.AccessToken, account.FactorId!, ct);
        challenge.Status.Should().Be(System.Net.HttpStatusCode.OK, because: challenge.Describe());
        var step = await NextTotpStepAsync(account, ct);
        var code = Totp.GenerateForStep(account.TotpSecret!, step);
        var verified = await Auth.VerifyFactorAsync(account.AccessToken, account.FactorId!, challenge.Text("id")!, code, ct);
        verified.Status.Should().Be(System.Net.HttpStatusCode.OK, because: verified.Describe());
        account.AccessToken = verified.Text("access_token")!;
        return verified;
    }

    /// <summary>The newest step the server accepts that this account has not used yet; waits for the next step when none is left.</summary>
    private static async Task<long> NextTotpStepAsync(TestAccount account, CancellationToken ct)
    {
        while (true)
        {
            var current = Totp.StepOf(DateTimeOffset.UtcNow);
            var step = Math.Max(current, account.LastTotpStep + 1);
            if (step <= current + 1)
            {
                account.LastTotpStep = step;
                return step;
            }

            await Task.Delay(TimeSpan.FromSeconds(1), ct);
        }
    }

    public Task<HttpResponseMessage> Get(TestAccount account, string path, CancellationToken ct) =>
        SendAsync(HttpMethod.Get, path, account.AccessToken, null, ct);

    public Task<HttpResponseMessage> Post<T>(TestAccount account, string path, T body, CancellationToken ct) =>
        SendAsync(HttpMethod.Post, path, account.AccessToken, JsonContent.Create(body), ct);

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string accessToken, HttpContent? content, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, path) { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return await Api.SendAsync(request, ct);
    }

    /// <summary>The problem code of an error answer (<c>application/problem+json</c> with a <c>code</c> member).</summary>
    public static async Task<string?> ProblemCodeAsync(HttpResponseMessage response, CancellationToken ct)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        return document.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
    }

    /// <summary>
    /// The server reloads the code-only templates a few seconds after it starts; until then it sends its default link
    /// e-mail. A probe sign-up whose e-mail carries no code is retried with a new address (an address gets one e-mail a
    /// minute), until a coded message arrives or the overall deadline passes.
    /// </summary>
    private async Task WaitForTemplatesAsync()
    {
        var deadline = DateTimeOffset.UtcNow + TimeSpan.FromSeconds(90);
        for (var attempt = 1; ; attempt++)
        {
            var probe = StudentAddress($"probe{attempt}");
            await Mail.ClearAsync(probe, Never);
            var signUp = await Auth.SignUpAsync(probe, Password, Never);
            if ((int)signUp.Status != 200)
            {
                throw new InvalidOperationException("The probe sign-up was refused: " + signUp.Describe());
            }

            if (await Mail.TryWaitForCodeAsync(probe, TimeSpan.FromSeconds(6), Never) is not null)
            {
                return;
            }

            if (DateTimeOffset.UtcNow > deadline)
            {
                throw new TimeoutException($"The Auth server still sent e-mails without a code after {attempt} probes.");
            }
        }
    }
}
