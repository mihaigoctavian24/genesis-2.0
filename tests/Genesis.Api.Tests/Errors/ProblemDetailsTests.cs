using System.Net;
using System.Text.Json;
using Genesis.Api.Tests.Infrastructure;

namespace Genesis.Api.Tests.Errors;

public sealed class ProblemDetailsTests : IDisposable
{
    private readonly GenesisApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    private HttpClient Authenticated() => _factory.Client(_factory.Issuer.CreateToken());

    [Fact]
    public async Task UnknownApiPathReturnsNotFoundProblem()
    {
        var response = await Authenticated().GetAsync("/api/v1/does-not-exist", TestContext.Current.CancellationToken);

        var problem = await AssertProblem(response, HttpStatusCode.NotFound, "resource.not_found");
        problem.GetProperty("instance").GetString().Should().Be("/api/v1/does-not-exist");
    }

    [Fact]
    public async Task UnknownApiPathWithoutATokenIsUnauthenticated()
    {
        var response = await _factory.Client(null).GetAsync("/api/v1/does-not-exist", TestContext.Current.CancellationToken);

        await AssertProblem(response, HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    [Fact]
    public async Task WrongMethodOnAKnownPathReturnsMethodNotAllowed()
    {
        using var content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json");

        var response = await Authenticated().PostAsync("/api/v1/me", content, TestContext.Current.CancellationToken);

        await AssertProblem(response, HttpStatusCode.MethodNotAllowed, "request.rejected");
    }

    [Fact]
    public async Task UnhandledExceptionReturnsAGenericProblem()
    {
        var response = await Authenticated().GetAsync("/api/v1/__test/throw", TestContext.Current.CancellationToken);

        await AssertProblem(response, HttpStatusCode.InternalServerError, "platform.unexpected");
        var raw = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        raw.Should().NotContain("InvalidOperationException");
        raw.Should().NotContain("secret internal failure detail");
        raw.Should().NotContain("Genesis.Api");
        raw.Should().NotContain("   at ");
    }

    [Fact]
    public async Task MalformedJsonReturnsABadRequestProblem()
    {
        using var content = new StringContent("{ not json", System.Text.Encoding.UTF8, "application/json");

        var response = await Authenticated().PostAsync("/api/v1/__test/echo", content, TestContext.Current.CancellationToken);

        await AssertProblem(response, HttpStatusCode.BadRequest, "request.malformed");
    }

    [Fact]
    public async Task AnOversizedBodyReturnsAPayloadTooLargeProblemNotABadRequest()
    {
        using var content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json");

        var response = await Authenticated().PostAsync("/api/v1/__test/too-large", content, TestContext.Current.CancellationToken);

        await AssertProblem(response, HttpStatusCode.RequestEntityTooLarge, "request.payload_too_large");
    }

    [Fact]
    public async Task ServerSideJsonFailureIsAServerError()
    {
        var response = await Authenticated().GetAsync("/api/v1/__test/throw-json", TestContext.Current.CancellationToken);

        await AssertProblem(response, HttpStatusCode.InternalServerError, "platform.unexpected");
    }

    [Fact]
    public async Task UnauthenticatedCallKeepsItsProblemShape()
    {
        var response = await _factory.Client(null).GetAsync("/api/v1/__test/whoami", TestContext.Current.CancellationToken);

        await AssertProblem(response, HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    [Fact]
    public async Task ApiResponsesCarryHardeningHeaders()
    {
        var response = await Authenticated().GetAsync("/api/v1/__test/whoami", TestContext.Current.CancellationToken);

        response.Headers.GetValues("X-Content-Type-Options").Should().ContainSingle().Which.Should().Be("nosniff");
        response.Headers.CacheControl.Should().NotBeNull();
        response.Headers.CacheControl!.NoStore.Should().BeTrue();
    }

    [Fact]
    public async Task ProblemResponsesAlsoCarryHardeningHeaders()
    {
        var response = await _factory.Client(null).GetAsync("/api/v1/__test/whoami", TestContext.Current.CancellationToken);

        response.Headers.GetValues("X-Content-Type-Options").Should().ContainSingle().Which.Should().Be("nosniff");
        response.Headers.CacheControl.Should().NotBeNull();
        response.Headers.CacheControl!.NoStore.Should().BeTrue();
    }

    private static async Task<JsonElement> AssertProblem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        response.StatusCode.Should().Be(status);
        response.Content.Headers.ContentType.Should().NotBeNull();
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        problem.GetProperty("code").GetString().Should().Be(code);
        problem.GetProperty("traceId").GetString().Should().NotBeNullOrWhiteSpace();
        problem.GetProperty("status").GetInt32().Should().Be((int)status);
        return problem;
    }
}
