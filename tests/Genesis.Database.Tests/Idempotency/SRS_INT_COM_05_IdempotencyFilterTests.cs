using System.Net;
using System.Text;
using System.Text.Json;
using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Idempotency;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;
using Genesis.Database.Tests.Registry.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Genesis.Database.Tests.Idempotency;

/// <summary>
/// SRS-INT-COM-05 (D-43, D-57e) through the real pipeline: a probe endpoint stores its response with the filter's context in its own
/// transaction. A retry is answered from the stored row without running the endpoint again, another body under the same key is
/// 422, an invalid key is 400, no key means no storing, and two simultaneous requests produce one effect and one replay.
/// </summary>
public sealed class SRS_INT_COM_05_IdempotencyFilterTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Url = "/api/v1/__test/idempotent";

    private TestDatabase _database = null!;
    private RegistryApiFactory _factory = null!;
    private EffectProbe _probe = null!;
    private HttpClient _client = null!;
    private Guid _actor;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _database = await postgres.CloneAsync(nameof(SRS_INT_COM_05_IdempotencyFilterTests));
        _actor = await CalendarTestData.SeedActorAsync(_database);
        _probe = new EffectProbe();
        _factory = new RegistryApiFactory(_database);
        var host = _factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.AddSingleton(_probe);
            services.AddSingleton<IStartupFilter, ProbeStartupFilter>();
        }));
        _client = host.CreateClient();
        _client.DefaultRequestHeaders.Add(TestAuthHandler.UserHeader, _actor.ToString());
        _client.DefaultRequestHeaders.Add(HeaderSnapshotReader.RolesHeader, "general_secretariat");
        _hostToDispose = host;
    }

    private Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program>? _hostToDispose;

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        _hostToDispose?.Dispose();
        await _factory.DisposeAsync();
        await _database.DisposeAsync();
    }

    // The row keeps the body as jsonb, which normalizes spacing and key order: the replay is the same JSON value, not the same text.
    private static async Task AssertSameJsonAsync(HttpResponseMessage expected, HttpResponseMessage actual)
    {
        var first = System.Text.Json.Nodes.JsonNode.Parse(await expected.Content.ReadAsStringAsync(Ct));
        var second = System.Text.Json.Nodes.JsonNode.Parse(await actual.Content.ReadAsStringAsync(Ct));
        System.Text.Json.Nodes.JsonNode.DeepEquals(first, second).Should().BeTrue("the replayed body must be the stored response");
    }

    private static string NewKey() => "key-" + Guid.NewGuid().ToString("N");

    private async Task<HttpResponseMessage> PostAsync(string body, string? key, bool failAfterStoring = false)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, failAfterStoring ? Url + "?fail=true" : Url)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        if (key is not null)
        {
            request.Headers.TryAddWithoutValidation("Idempotency-Key", key);
        }

        return await _client.SendAsync(request, Ct);
    }

    private async Task<long> RowCountAsync(string key)
    {
        await using var session = await Session.BeginAsync(_database, DatabaseRoles.Migrator);
        return await session.ScalarAsync<long>("SELECT count(*) FROM idempotency_request WHERE key = $1", key);
    }

    [Fact]
    public async Task ARetryWithTheSameKeyAndBodyGetsTheStoredResponseAndTheEndpointRunsOnce()
    {
        var key = NewKey();

        var first = await PostAsync("""{"name":"alpha"}""", key);
        var second = await PostAsync("""{"name":"alpha"}""", key);

        first.StatusCode.Should().Be(HttpStatusCode.Accepted);
        first.Headers.Contains("Idempotent-Replayed").Should().BeFalse();
        second.StatusCode.Should().Be(HttpStatusCode.Accepted);
        second.Headers.GetValues("Idempotent-Replayed").Should().Equal("true");
        second.Headers.Location!.ToString().Should().Be(first.Headers.Location!.ToString());
        await AssertSameJsonAsync(first, second);
        _probe.Effects.Should().Be(1);
        (await RowCountAsync(key)).Should().Be(1);
    }

    [Fact]
    public async Task TheSameKeyWithAnotherBodyIsRefusedAs422KeyReused()
    {
        var key = NewKey();
        await PostAsync("""{"name":"alpha"}""", key);

        var second = await PostAsync("""{"name":"beta"}""", key);

        second.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        var problem = await second.Content.ReadFromJsonAsync<JsonElement>(Ct);
        problem.GetProperty("code").GetString().Should().Be("idempotency.key_reused");
        _probe.Effects.Should().Be(1);
    }

    [Fact]
    public async Task TheSameKeyAndBodyWithAnotherQueryStringIsAnotherRequest()
    {
        var key = NewKey();
        (await PostAsync("""{"name":"alpha"}""", key)).StatusCode.Should().Be(HttpStatusCode.Accepted);

        using var request = new HttpRequestMessage(HttpMethod.Post, Url + "?fail=false")
        {
            Content = new StringContent("""{"name":"alpha"}""", Encoding.UTF8, "application/json"),
        };
        request.Headers.TryAddWithoutValidation("Idempotency-Key", key);
        var second = await _client.SendAsync(request, Ct);

        second.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await second.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString().Should().Be("idempotency.key_reused");
        _probe.Effects.Should().Be(1);
    }

    [Theory]
    [InlineData("short")]
    [InlineData("has a space in it")]
    public async Task AnInvalidKeyIsABadRequestThatNamesTheHeader(string key)
    {
        var response = await PostAsync("""{"name":"alpha"}""", key);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        problem.GetProperty("code").GetString().Should().Be("request.malformed");
        problem.GetProperty("detail").GetString().Should().Contain("Idempotency-Key");
        _probe.Effects.Should().Be(0);
    }

    [Fact]
    public async Task AKeyLongerThan128CharactersIsABadRequest()
    {
        var response = await PostAsync("""{"name":"alpha"}""", new string('k', 129));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task WithoutAKeyTheEndpointRunsEveryTimeAndStoresNothing()
    {
        var first = await PostAsync("""{"name":"alpha"}""", null);
        var second = await PostAsync("""{"name":"alpha"}""", null);

        first.StatusCode.Should().Be(HttpStatusCode.Accepted);
        second.StatusCode.Should().Be(HttpStatusCode.Accepted);
        second.Headers.Contains("Idempotent-Replayed").Should().BeFalse();
        _probe.Effects.Should().Be(2);
    }

    [Fact]
    public async Task AFailureAfterStoringTheResponseLeavesNoRowSoTheRetryRunsTheEndpointAgain()
    {
        var key = NewKey();

        var failed = await PostAsync("""{"name":"alpha"}""", key, failAfterStoring: true);
        failed.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        (await RowCountAsync(key)).Should().Be(0);

        var retry = await PostAsync("""{"name":"alpha"}""", key);

        retry.StatusCode.Should().Be(HttpStatusCode.Accepted);
        retry.Headers.Contains("Idempotent-Replayed").Should().BeFalse();
        (await RowCountAsync(key)).Should().Be(1);
    }

    [Fact]
    public async Task TwoSimultaneousRequestsWithTheSameKeyProduceOneEffectAndOneReplay()
    {
        var key = NewKey();
        _probe.HoldUntilBoth();

        var both = await Task.WhenAll(PostAsync("""{"name":"alpha"}""", key), PostAsync("""{"name":"alpha"}""", key));

        both.Should().OnlyContain(r => r.StatusCode == HttpStatusCode.Accepted);
        both.Count(r => r.Headers.Contains("Idempotent-Replayed")).Should().Be(1);
        await AssertSameJsonAsync(both[0], both[1]);
        (await RowCountAsync(key)).Should().Be(1);
    }

    [Fact]
    public async Task AMultipartRequestIsFingerprintedByTheEndpointFromItsFileAndFieldsNotItsRawBody()
    {
        var key = NewKey();
        var fileHash = new byte[] { 1, 2, 3 };

        var first = await ApplyAsync(_client, key, fileHash, "boundary-one", [new("kind", "teachers"), new("mode", "dry-run")], Ct);
        var second = await ApplyAsync(_client, key, fileHash, "boundary-two", [new("mode", "dry-run"), new("kind", "teachers")], Ct);
        var other = await ApplyAsync(_client, key, [9, 9], "boundary-three", [new("kind", "teachers"), new("mode", "dry-run")], Ct);

        first.StatusCode.Should().Be(HttpStatusCode.Accepted);
        second.StatusCode.Should().Be(HttpStatusCode.Accepted);
        second.Headers.GetValues("Idempotent-Replayed").Should().Equal("true");
        other.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    private static async Task<HttpResponseMessage> ApplyAsync(
        HttpClient client,
        string key,
        byte[] fileHash,
        string boundary,
        KeyValuePair<string, string>[] fields,
        CancellationToken ct)
    {
        using var content = new MultipartFormDataContent(boundary)
        {
            { new ByteArrayContent(fileHash), "file", "data.csv" },
        };
        foreach (var field in fields)
        {
            content.Add(new StringContent(field.Value), field.Key);
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/__test/idempotent-multipart") { Content = content };
        request.Headers.TryAddWithoutValidation("Idempotency-Key", key);
        return await client.SendAsync(request, ct);
    }

    /// <summary>The endpoints and counters of the probe; shared with the host as a singleton.</summary>
    internal sealed class EffectProbe
    {
        private int _effects;
        private TaskCompletionSource? _gate;
        private int _arrived;

        public int Effects => Volatile.Read(ref _effects);

        public void Run() => Interlocked.Increment(ref _effects);

        public void HoldUntilBoth()
        {
            _arrived = 0;
            _gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        public async Task WaitForPeerAsync()
        {
            if (_gate is { } gate)
            {
                if (Interlocked.Increment(ref _arrived) == 2)
                {
                    gate.TrySetResult();
                }

                await gate.Task;
            }
        }
    }

    private sealed class ProbeStartupFilter(EffectProbe probe) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            next(app);
            app.UseEndpoints(endpoints =>
            {
                endpoints.MapPost(
                        "/api/v1/__test/idempotent",
                        async (HttpContext http, ICallerContext caller, IUnitOfWork unitOfWork, IIdempotencyStore store, ProbeBody body, bool? fail, CancellationToken ct) =>
                        {
                            await probe.WaitForPeerAsync();
                            probe.Run();
                            var id = Guid.CreateVersion7();
                            var location = $"/api/v1/__test/things/{id}";
                            await using var scope = await unitOfWork.BeginAsync(await caller.GetRlsContextAsync(ct), ct);
                            if (IdempotencyContext.From(http) is { } context)
                            {
                                await store.CompleteAsync(scope, context, StatusCodes.Status202Accepted, new { id, body.Name }, location, ct);
                            }

                            if (fail == true)
                            {
                                throw new InvalidOperationException("the operation failed before commit");
                            }

                            await scope.CommitAsync(ct);
                            return Results.Accepted(location, new { id, body.Name });
                        })
                    .RequireAuthorization()
                    .WithIdempotency();

                endpoints.MapPost(
                        "/api/v1/__test/idempotent-multipart",
                        async (HttpContext http, ICallerContext caller, IUnitOfWork unitOfWork, IIdempotencyStore store, CancellationToken ct) =>
                        {
                            var form = await http.Request.ReadFormAsync(ct);
                            await using var file = form.Files["file"]!.OpenReadStream();
                            var fileHash = await System.Security.Cryptography.SHA256.HashDataAsync(file, ct);
                            var fields = form.Where(f => f.Key != "file").Select(f => new KeyValuePair<string, string>(f.Key, f.Value.ToString()));
                            if (await IdempotencyFilter.ApplyMultipartAsync(http, fileHash, fields, ct) is { } early)
                            {
                                return early;
                            }

                            probe.Run();
                            await using var scope = await unitOfWork.BeginAsync(await caller.GetRlsContextAsync(ct), ct);
                            if (IdempotencyContext.From(http) is { } context)
                            {
                                await store.CompleteAsync(scope, context, StatusCodes.Status202Accepted, new { accepted = true }, null, ct);
                            }

                            await scope.CommitAsync(ct);
                            return Results.Accepted(null, new { accepted = true });
                        })
                    .DisableAntiforgery()
                    .RequireAuthorization()
                    .WithIdempotency();
            });
        };
    }

    internal sealed record ProbeBody(string Name);
}
