using System.Net;
using System.Text.Json.Nodes;
using Genesis.Contracts.Academic;
using Genesis.Contracts.Errors;
using Genesis.Database.Tests.Academic;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Idempotency;

/// <summary>
/// SRS-INT-COM-05 (D-43) on the first real endpoint that honours <c>Idempotency-Key</c>, <c>POST /offerings/generate</c>: a retry of
/// a completed request gets the stored response and writes nothing, the same key with another body is 422, a request without a key
/// runs as usual, and a refused request leaves no key behind.
/// </summary>
public sealed class SRS_INT_COM_05_IdempotentEndpointTests(PostgresFixture fixture) : IAsyncLifetime
{
    private AcademicTestData _academic = null!;
    private OfferingTestData _offerings = null!;
    private Guid _program;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _academic = await AcademicTestData.CreateAsync(fixture, nameof(SRS_INT_COM_05_IdempotentEndpointTests));
        _offerings = new OfferingTestData(_academic);
        await _offerings.AddFullPeriodAsync();
        var (program, _) = await _academic.CreateProgramAsync();
        _program = program.Id;
        await _offerings.NewTreeAsync(_program);
        await _offerings.NewCourseAsync(_program, "IDEM1", OfferingTestData.Hours(lecture: 2, seminar: 1));
        await _offerings.NewCourseAsync(_program, "IDEM2", OfferingTestData.Hours(project: 1));
    }

    public async ValueTask DisposeAsync() => await _academic.DisposeAsync();

    private HttpClient Sf1 => _academic.Sf(_academic.F1);

    private OfferingGenerationRequest Request(params int[] years) => OfferingTestData.Request(_offerings.Semester, [_program], years);

    private static string NewKey() => "key-" + Guid.NewGuid().ToString("N");

    private async Task<long> KeyRowsAsync(string key)
    {
        await using var s = await Session.BeginAsync(_academic.Data.Database, DatabaseRoles.Migrator);
        return await s.ScalarAsync<long>("SELECT count(*) FROM idempotency_request WHERE key = $1", key);
    }

    private static async Task<JsonNode?> JsonOfAsync(HttpResponseMessage response) => JsonNode.Parse(await response.Content.ReadAsStringAsync(Ct));

    [Fact]
    public async Task SRS_INT_COM_05_a_retry_with_the_same_key_and_body_replays_the_response_and_writes_nothing()
    {
        var key = NewKey();

        using var first = await OfferingTestData.PostGenerateAsync(Sf1, Request(1), key);
        var afterFirst = await _offerings.CountsAsync();
        using var second = await OfferingTestData.PostGenerateAsync(Sf1, Request(1), key);

        first.StatusCode.Should().Be(HttpStatusCode.OK, because: await first.Content.ReadAsStringAsync(Ct));
        first.Headers.Contains("Idempotent-Replayed").Should().BeFalse();
        second.StatusCode.Should().Be(HttpStatusCode.OK);
        second.Headers.GetValues("Idempotent-Replayed").Should().Equal("true");
        JsonNode.DeepEquals(await JsonOfAsync(second), await JsonOfAsync(first)).Should().BeTrue(because: "the replay is the stored response");
        (await second.Content.ReadFromJsonAsync<OfferingGenerationResultDto>(Ct))!.Created.Should().Be(2, because: "a fresh run would have found both offerings existing");
        (await _offerings.CountsAsync()).Should().Be(afterFirst, because: "the retry wrote nothing");
        (await KeyRowsAsync(key)).Should().Be(1);
    }

    [Fact]
    public async Task SRS_INT_COM_05_the_same_key_with_another_body_is_422_key_reused_and_writes_nothing()
    {
        var key = NewKey();
        using var first = await OfferingTestData.PostGenerateAsync(Sf1, Request(1), key);
        var afterFirst = await _offerings.CountsAsync();

        using var other = await OfferingTestData.PostGenerateAsync(Sf1, Request(1, 2), key);

        other.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await other.Content.ReadFromJsonAsync<GenesisProblem>(Ct))!.Code.Should().Be("idempotency.key_reused");
        other.Headers.Contains("Idempotent-Replayed").Should().BeFalse();
        (await _offerings.CountsAsync()).Should().Be(afterFirst);
    }

    [Fact]
    public async Task SRS_INT_COM_05_without_a_key_the_endpoint_runs_normally_and_stores_nothing()
    {
        using var first = await OfferingTestData.PostGenerateAsync(Sf1, Request(1));
        using var second = await OfferingTestData.PostGenerateAsync(Sf1, Request(1));

        (await first.Content.ReadFromJsonAsync<OfferingGenerationResultDto>(Ct))!.Created.Should().Be(2);
        (await second.Content.ReadFromJsonAsync<OfferingGenerationResultDto>(Ct))!.Should().Match<OfferingGenerationResultDto>(r => r.Created == 0 && r.Existing == 2);
        second.Headers.Contains("Idempotent-Replayed").Should().BeFalse();
        await using var s = await Session.BeginAsync(_academic.Data.Database, DatabaseRoles.Migrator);
        (await s.ScalarAsync<long>("SELECT count(*) FROM idempotency_request WHERE path = '/api/v1/offerings/generate'")).Should().Be(0);
    }

    [Fact]
    public async Task SRS_INT_COM_05_a_refused_request_leaves_no_key_behind()
    {
        var key = NewKey();

        using var refused = await OfferingTestData.PostGenerateAsync(_academic.Sf(_academic.F2), Request(1), key);
        var untouched = await _offerings.CountsAsync();

        refused.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await KeyRowsAsync(key)).Should().Be(0, because: "only a request that wrote stores its response");
        using var retried = await OfferingTestData.PostGenerateAsync(Sf1, Request(1), key);
        (await KeyRowsAsync(key)).Should().Be(1);
        retried.StatusCode.Should().Be(HttpStatusCode.OK);
        retried.Headers.Contains("Idempotent-Replayed").Should().BeFalse(because: "the refusal was not stored, so the key was still free");
        (await _offerings.CountsAsync()).Offerings.Should().BeGreaterThan(untouched.Offerings);
    }

    [Fact]
    public async Task SRS_INT_COM_05_the_key_is_private_to_the_user_who_sent_it()
    {
        var key = NewKey();
        using var first = await OfferingTestData.PostGenerateAsync(Sf1, Request(1), key);
        var afterFirst = await _offerings.CountsAsync();

        // another secretariat user of the same faculty is another caller: the same key does not replay the first response
        using var other = _academic.Data.Factory.CreateClient();
        other.DefaultRequestHeaders.Add(TestAuthHandler.UserHeader, (await OtherUserAsync()).ToString());
        other.DefaultRequestHeaders.Add(HeaderSnapshotReader.RolesHeader, "faculty_secretariat");
        other.DefaultRequestHeaders.Add(HeaderSnapshotReader.FacultiesHeader, _academic.F1.ToString());
        using var second = await OfferingTestData.PostGenerateAsync(other, Request(1), key);

        second.StatusCode.Should().Be(HttpStatusCode.OK, because: await second.Content.ReadAsStringAsync(Ct));
        second.Headers.Contains("Idempotent-Replayed").Should().BeFalse();
        (await second.Content.ReadFromJsonAsync<OfferingGenerationResultDto>(Ct))!.Existing.Should().Be(2);
        (await _offerings.CountsAsync()).Should().Be(afterFirst);
    }

    private async Task<Guid> OtherUserAsync()
    {
        var id = Guid.CreateVersion7();
        await using var s = await Session.BeginAsync(_academic.Data.Database, DatabaseRoles.Migrator);
        await s.ExecAsync("INSERT INTO app_user (id, email, display_name) VALUES ($1, $2, 'Other secretariat')", id, $"{id:N}@ura.example");
        await s.CommitAsync();
        return id;
    }

    [Fact]
    public async Task SRS_INT_COM_05_the_contract_documents_the_key_on_the_generate_operation()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "contracts", "openapi.json")))
        {
            directory = directory.Parent;
        }

        var contract = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(directory!.FullName, "contracts", "openapi.json"), Ct))!;

        var operation = contract["paths"]!["/api/v1/offerings/generate"]!["post"]!;

        operation["parameters"]!.AsArray().Select(p => (string?)p!["name"]).Should().Contain("Idempotency-Key");
        operation["responses"]!["200"]!["headers"]!.AsObject().Select(h => h.Key).Should().Contain("Idempotent-Replayed");
    }
}
